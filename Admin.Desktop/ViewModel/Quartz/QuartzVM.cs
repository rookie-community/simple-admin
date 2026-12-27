using Admin.Desktop.Tools;
using Admin.Desktop.View.Quartz;
using Admin.Jobs;
using Admin.Permissions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using Microsoft.Extensions.Logging;
using System.Collections;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Threading;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Http.Client;
using MessageBox = HandyControl.Controls.MessageBox;

namespace Admin.Desktop.ViewModel.Quartz
{
    /// <summary>
    /// 执行日志状态筛选项（Value 为空表示全部状态）。
    /// </summary>
    public sealed class JobLogStatusOption
    {
        public JobLogStatus? Value { get; init; }

        public string Text { get; init; } = string.Empty;
    }

    /// <summary>
    /// 任务调度页面：左侧任务配置（AppJobConfigs 持久化），右侧选中任务的执行日志（AppJobLogs 持久化）。
    /// </summary>
    public partial class QuartzVM : ObservableObject, ITransientDependency
    {
        private readonly IJobAppService _jobAppService;
        private readonly ILogger<QuartzVM> _logger;

        private bool _isInitialized;
        private bool _isLoadingData;
        private bool _isLoadingLogs;
        private bool _suppressSelectionChanged;
        private bool _canViewLogs;
        private DispatcherTimer? _refreshTimer;

        #region 左侧：任务配置

        [ObservableProperty]
        public partial string Keyword { get; set; } = string.Empty;

        [ObservableProperty]
        public partial ObservableCollection<JobConfigDto> JobConfigs { get; set; } = new();

        /// <summary>当前选中的任务配置，变化时驱动右侧执行日志加载。</summary>
        [ObservableProperty]
        public partial JobConfigDto? SelectedJobConfig { get; set; }

        [ObservableProperty]
        public partial int PageIndex { get; set; } = 1;

        [ObservableProperty]
        public partial long TotalCount { get; set; }

        [ObservableProperty]
        public partial int DataCountPerPage { get; set; } = 30;

        #endregion

        #region 右侧：执行日志

        [ObservableProperty]
        public partial ObservableCollection<JobLogDto> JobLogs { get; set; } = new();

        [ObservableProperty]
        public partial ObservableCollection<JobLogStatusOption> LogStatusOptions { get; set; } = new();

        [ObservableProperty]
        public partial JobLogStatusOption? SelectedLogStatusOption { get; set; }

        [ObservableProperty]
        public partial int LogPageIndex { get; set; } = 1;

        [ObservableProperty]
        public partial long LogTotalCount { get; set; }

        [ObservableProperty]
        public partial int LogDataCountPerPage { get; set; } = 30;

        /// <summary>右侧标题：当前选中任务信息。</summary>
        public string SelectedConfigTitle => SelectedJobConfig == null
            ? "执行日志：请先在左侧选择一个任务"
            : $"执行日志：{SelectedJobConfig.DisplayName}（{SelectedJobConfig.JobName}）";

        #endregion

        [ObservableProperty]
        public partial string DialogContainerToken { get; set; } = Guid.NewGuid().ToString();

        [ObservableProperty]
        public partial Dictionary<string, Visibility> BtnPerms { get; set; } = new();

        public QuartzView Owner { get; private set; } = null!;

        /// <summary>
        /// 页面按钮键名 -> 权限编码 的映射，键名需与 QuartzView 中 Visibility="{Binding BtnPerms[键名]}" 一致。
        /// </summary>
        private static readonly Dictionary<string, string> BtnPermissionMap = new()
        {
            ["QueryBtn"] = AdminPermissions.Scheduler,
            ["ResetBtn"] = AdminPermissions.Scheduler,
            ["CreateBtn"] = AdminPermissions.SchedulerActions.Create,
            ["EditBtn"] = AdminPermissions.SchedulerActions.Update,
            ["DeleteBtn"] = AdminPermissions.SchedulerActions.Delete,
            ["BatchDeleteBtn"] = AdminPermissions.SchedulerActions.Delete,
            ["BatchEnableBtn"] = AdminPermissions.SchedulerActions.Toggle,
            ["BatchPauseBtn"] = AdminPermissions.SchedulerActions.Toggle,
            ["RunOnceBtn"] = AdminPermissions.SchedulerActions.RunOnce,
            ["ViewLogsPanel"] = AdminPermissions.SchedulerActions.ViewLogs,
            ["LogRefreshBtn"] = AdminPermissions.SchedulerActions.ViewLogs,
            ["ClearLogsBtn"] = AdminPermissions.SchedulerActions.ClearLogs,
        };

        public QuartzVM(IJobAppService jobAppService, ILogger<QuartzVM> logger)
        {
            _jobAppService = jobAppService;
            _logger = logger;
            BtnPerms = ButtonPermissionBuilder.Build(BtnPermissionMap);
            LogStatusOptions = new ObservableCollection<JobLogStatusOption>
            {
                new() { Value = null, Text = "全部状态" },
                new() { Value = JobLogStatus.Running, Text = "运行中" },
                new() { Value = JobLogStatus.Success, Text = "成功" },
                new() { Value = JobLogStatus.Failed, Text = "失败" },
                new() { Value = JobLogStatus.Cancelled, Text = "已取消" },
            };
            SelectedLogStatusOption = LogStatusOptions[0];
        }

        internal async Task InitialAsync(QuartzView owner)
        {
            Owner = owner;
            StartTimer();
            if (_isInitialized)
            {
                return;
            }
            _isInitialized = true;
            _canViewLogs = BtnPerms.TryGetValue("ViewLogsPanel", out var logsVisibility)
                && logsVisibility == Visibility.Visible;

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await LoadDataAsync();
            }
            catch (AbpRemoteCallException abpRemoteCallException)
            {
                _logger.LogError(abpRemoteCallException, "初始化任务调度页面失败");
                MessageBox.Error(abpRemoteCallException.Details, abpRemoteCallException.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "初始化任务调度页面失败");
                MessageBox.Error(ex.Message);
            }
            finally
            {
                loadDialog.Close();
            }
        }

        /// <summary>页面卸载时停止日志自动刷新定时器，避免泄漏。</summary>
        public void StopTimer()
        {
            if (_refreshTimer != null)
            {
                _refreshTimer.Stop();
                _refreshTimer = null;
            }
        }

        private void StartTimer()
        {
            if (_refreshTimer == null)
            {
                _refreshTimer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
                _refreshTimer.Tick += async (s, e) => await OnRefreshTimerTickAsync();
            }
            _refreshTimer.Stop();
            _refreshTimer.Start();
        }

        private async Task OnRefreshTimerTickAsync()
        {
            if (!_isInitialized || _isLoadingLogs || !_canViewLogs || SelectedJobConfig == null)
            {
                return;
            }
            await LoadLogsAsync(showLoading: false);
        }

        partial void OnSelectedJobConfigChanged(JobConfigDto? value)
        {
            OnPropertyChanged(nameof(SelectedConfigTitle));
            if (_suppressSelectionChanged || !_isInitialized)
            {
                return;
            }
            LogPageIndex = 1;
            _ = ReloadLogsAsync();
        }

        partial void OnSelectedLogStatusOptionChanged(JobLogStatusOption? value)
        {
            if (_suppressSelectionChanged || !_isInitialized)
            {
                return;
            }
            LogPageIndex = 1;
            _ = ReloadLogsAsync();
        }

        #region 左侧：任务配置操作

        [RelayCommand]
        private async Task SearchAsync()
        {
            PageIndex = 1;
            await QueryDataWithDialogAsync();
        }

        [RelayCommand]
        private async Task ResetAsync()
        {
            Keyword = string.Empty;
            PageIndex = 1;
            await QueryDataWithDialogAsync();
        }

        [RelayCommand]
        private async Task PageChangedAsync()
        {
            await QueryDataWithDialogAsync();
        }

        [RelayCommand]
        private async Task AddAsync()
        {
            try
            {
                var view = new JobConfigCreateView();
                if (view.ShowDialog() == true)
                {
                    Growl.Success("任务创建成功");
                    await LoadDataAsync();
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "新增任务配置失败");
                MessageBox.Error(ex.Message);
            }
        }

        [RelayCommand]
        private async Task EditAsync(Guid id)
        {
            try
            {
                var view = new JobConfigEditView(id);
                if (view.ShowDialog() == true)
                {
                    Growl.Success("任务已更新");
                    await LoadDataAsync();
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "编辑任务配置失败");
                MessageBox.Error(ex.Message);
            }
        }

        [RelayCommand]
        private async Task DeleteAsync(Guid id)
        {
            var config = JobConfigs.FirstOrDefault(x => x.Id == id);
            var name = config?.DisplayName ?? config?.JobName ?? "该任务";
            if (MessageBox.Ask($"确认删除任务「{name}」？删除后将从调度器移除，该任务的执行日志也会一并删除。") != MessageBoxResult.OK)
            {
                return;
            }

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                var count = await _jobAppService.DeleteAsync(new DeleteJobConfigsInput
                {
                    Ids = new List<Guid> { id },
                });
                if (count > 0)
                {
                    Growl.Success("任务已删除");
                }
                else
                {
                    Growl.Warning("任务不存在或已被删除");
                }
                await LoadDataAsync();
            }
            catch (AbpRemoteCallException abpRemoteCallException)
            {
                _logger.LogError(abpRemoteCallException, "删除任务配置失败");
                MessageBox.Error(abpRemoteCallException.Details, abpRemoteCallException.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "删除任务配置失败");
                MessageBox.Error(ex.Message);
            }
            finally
            {
                loadDialog.Close();
            }
        }

        [RelayCommand]
        private async Task BatchDeleteAsync(IList sender)
        {
            var items = sender.OfType<JobConfigDto>().ToList();
            if (items.Count == 0)
            {
                MessageBox.Warning("请先勾选要删除的任务");
                return;
            }
            if (MessageBox.Ask($"确认删除选中的 {items.Count} 个任务？删除后将从调度器移除，这些任务的执行日志也会一并删除。") != MessageBoxResult.OK)
            {
                return;
            }

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                var count = await _jobAppService.DeleteAsync(new DeleteJobConfigsInput
                {
                    Ids = items.Select(x => x.Id).ToList(),
                });
                Growl.Success(count > 0 ? $"已删除 {count} 个任务" : "所选任务均已不存在");
                await LoadDataAsync();
            }
            catch (AbpRemoteCallException abpRemoteCallException)
            {
                _logger.LogError(abpRemoteCallException, "批量删除任务配置失败");
                MessageBox.Error(abpRemoteCallException.Details, abpRemoteCallException.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "批量删除任务配置失败");
                MessageBox.Error(ex.Message);
            }
            finally
            {
                loadDialog.Close();
            }
        }

        [RelayCommand]
        private async Task BatchEnableAsync(IList sender) => await BatchSetEnabledAsync(sender, true);

        [RelayCommand]
        private async Task BatchPauseAsync(IList sender) => await BatchSetEnabledAsync(sender, false);

        private async Task BatchSetEnabledAsync(IList sender, bool isEnabled)
        {
            var items = sender.OfType<JobConfigDto>().ToList();
            var actionName = isEnabled ? "启动" : "暂停";
            if (items.Count == 0)
            {
                MessageBox.Warning($"请先勾选要{actionName}的任务");
                return;
            }
            if (MessageBox.Ask($"确认{actionName}选中的 {items.Count} 个任务？") != MessageBoxResult.OK)
            {
                return;
            }

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                var count = await _jobAppService.SetEnabledAsync(new SetJobConfigEnabledInput
                {
                    Ids = items.Select(x => x.Id).ToList(),
                    IsEnabled = isEnabled,
                });
                Growl.Success(count > 0
                    ? $"已{actionName} {count} 个任务"
                    : $"所选任务均已处于{(isEnabled ? "启用" : "暂停")}状态");
                await LoadDataAsync();
            }
            catch (AbpRemoteCallException abpRemoteCallException)
            {
                _logger.LogError(abpRemoteCallException, "批量{Action}任务配置失败", actionName);
                MessageBox.Error(abpRemoteCallException.Details, abpRemoteCallException.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "批量{Action}任务配置失败", actionName);
                MessageBox.Error(ex.Message);
            }
            finally
            {
                loadDialog.Close();
            }
        }

        [RelayCommand]
        private async Task RunOnceAsync(Guid id)
        {
            var config = JobConfigs.FirstOrDefault(x => x.Id == id);
            var name = config?.DisplayName ?? config?.JobName ?? "该任务";
            if (MessageBox.Ask($"确认立即执行任务「{name}」？执行结果稍后可在右侧执行日志中查看。") != MessageBoxResult.OK)
            {
                return;
            }

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await _jobAppService.RunOnceAsync(id);
                Growl.Success("已触发执行，稍后可查看执行日志");
                await LoadLogsAsync(showLoading: false);
            }
            catch (AbpRemoteCallException abpRemoteCallException)
            {
                _logger.LogError(abpRemoteCallException, "立即执行任务失败");
                MessageBox.Error(abpRemoteCallException.Details, abpRemoteCallException.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "立即执行任务失败");
                MessageBox.Error(ex.Message);
            }
            finally
            {
                loadDialog.Close();
            }
        }

        /// <summary>带全屏加载框查询任务配置（搜索 / 重置 / 翻页共用）。</summary>
        private async Task QueryDataWithDialogAsync()
        {
            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await LoadDataAsync();
            }
            catch (AbpRemoteCallException abpRemoteCallException)
            {
                _logger.LogError(abpRemoteCallException, "加载任务配置失败");
                MessageBox.Error(abpRemoteCallException.Details, abpRemoteCallException.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "加载任务配置失败");
                MessageBox.Error(ex.Message);
            }
            finally
            {
                loadDialog.Close();
            }
        }

        private async Task LoadDataAsync()
        {
            if (_isLoadingData)
            {
                return;
            }
            _isLoadingData = true;
            try
            {
                var selectedId = SelectedJobConfig?.Id;
                var filter = string.IsNullOrWhiteSpace(Keyword) ? null : Keyword.Trim();
                var result = await _jobAppService.GetListAsync(new GetJobConfigsInput
                {
                    Filter = filter,
                    SkipCount = (PageIndex - 1) * DataCountPerPage,
                    MaxResultCount = DataCountPerPage,
                });

                // 删除末页最后一条等场景：当前页已超出总页数，回到第一页重新加载
                if (result.Items.Count == 0 && result.TotalCount > 0 && PageIndex > 1)
                {
                    PageIndex = 1;
                    result = await _jobAppService.GetListAsync(new GetJobConfigsInput
                    {
                        Filter = filter,
                        SkipCount = 0,
                        MaxResultCount = DataCountPerPage,
                    });
                }

                TotalCount = result.TotalCount;

                // 刷新后按 Id 复原选中项，避免右侧日志被无故清空
                _suppressSelectionChanged = true;
                try
                {
                    JobConfigs = new ObservableCollection<JobConfigDto>(result.Items);
                    SelectedJobConfig = JobConfigs.FirstOrDefault(x => x.Id == selectedId)
                        ?? JobConfigs.FirstOrDefault();
                }
                finally
                {
                    _suppressSelectionChanged = false;
                }
                OnPropertyChanged(nameof(SelectedConfigTitle));

                LogPageIndex = 1;
                await LoadLogsAsync(showLoading: false);
            }
            finally
            {
                _isLoadingData = false;
            }
        }

        #endregion

        #region 右侧：执行日志操作

        [RelayCommand]
        private async Task RefreshLogsAsync()
        {
            if (SelectedJobConfig == null)
            {
                MessageBox.Warning("请先在左侧选择一个任务");
                return;
            }
            await LoadLogsAsync(showLoading: true);
        }

        [RelayCommand]
        private async Task ClearLogsAsync()
        {
            if (SelectedJobConfig == null)
            {
                MessageBox.Warning("请先在左侧选择一个任务");
                return;
            }
            var config = SelectedJobConfig;
            if (MessageBox.Ask($"确认清空任务「{config.DisplayName}」的全部执行日志？") != MessageBoxResult.OK)
            {
                return;
            }

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                var count = await _jobAppService.ClearLogsAsync(config.Id);
                LogPageIndex = 1;
                await LoadLogsAsync(showLoading: false);
                Growl.Success(count > 0 ? $"已清空 {count} 条执行日志" : "没有可清空的日志");
            }
            catch (AbpRemoteCallException abpRemoteCallException)
            {
                _logger.LogError(abpRemoteCallException, "清空执行日志失败");
                MessageBox.Error(abpRemoteCallException.Details, abpRemoteCallException.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "清空执行日志失败");
                MessageBox.Error(ex.Message);
            }
            finally
            {
                loadDialog.Close();
            }
        }

        [RelayCommand]
        private async Task LogPageChangedAsync()
        {
            await LoadLogsAsync(showLoading: true);
        }

        /// <summary>选中任务 / 状态筛选变化触发的日志加载（异常仅记录，避免未观察到的任务异常）。</summary>
        private async Task ReloadLogsAsync()
        {
            try
            {
                await LoadLogsAsync(showLoading: false);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "加载任务执行日志失败");
            }
        }

        private async Task LoadLogsAsync(bool showLoading)
        {
            if (SelectedJobConfig == null || !_canViewLogs)
            {
                JobLogs = new ObservableCollection<JobLogDto>();
                LogTotalCount = 0;
                return;
            }
            if (_isLoadingLogs)
            {
                return;
            }
            _isLoadingLogs = true;
            Dialog? loadDialog = showLoading ? Dialog.Show<LoadingCircle>(DialogContainerToken) : null;
            try
            {
                var result = await _jobAppService.GetLogListAsync(new GetJobLogsInput
                {
                    JobConfigId = SelectedJobConfig.Id,
                    Status = SelectedLogStatusOption?.Value,
                    SkipCount = (LogPageIndex - 1) * LogDataCountPerPage,
                    MaxResultCount = LogDataCountPerPage,
                });
                LogTotalCount = result.TotalCount;
                JobLogs = new ObservableCollection<JobLogDto>(result.Items);
            }
            catch (AbpRemoteCallException abpRemoteCallException)
            {
                _logger.LogError(abpRemoteCallException, "加载任务执行日志失败");
                if (showLoading)
                {
                    MessageBox.Error(abpRemoteCallException.Details, abpRemoteCallException.Message);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "加载任务执行日志失败");
                if (showLoading)
                {
                    MessageBox.Error(ex.Message);
                }
            }
            finally
            {
                _isLoadingLogs = false;
                loadDialog?.Close();
            }
        }

        #endregion
    }
}
