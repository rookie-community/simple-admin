using Admin.Desktop.Tools;
using Admin.Desktop.View.Identity.BackgroundJobs;
using Admin.Permissions;
using Admin.Security;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.Windows;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Http.Client;
using MessageBox = HandyControl.Controls.MessageBox;

namespace Admin.Desktop.ViewModel.Identity.BackgroundJobs
{
    /// <summary>
    /// 后台作业队列（AbpBackgroundJobs 表；对应 Web 端 /Admin/BackgroundJobs）。
    /// 走共享应用服务 IAdminOpsAppService（权限口径与 Web 一致：Admin.BackgroundJobs 及重试 / 删除子权限）。
    /// </summary>
    public partial class BackgroundJobVM : ObservableObject, ITransientDependency
    {
        private readonly IAdminOpsAppService _opsAppService;
        private readonly ILogger<BackgroundJobVM> _logger;

        [ObservableProperty]
        public partial string JobName { get; set; } = string.Empty;

        [ObservableProperty]
        public partial int SelectedStateIndex { get; set; }

        [ObservableProperty]
        public partial ObservableCollection<AdminBackgroundJobDto> Jobs { get; set; } = new();

        [ObservableProperty]
        public partial int PageIndex { get; set; } = 1;

        [ObservableProperty]
        public partial long TotalCount { get; set; }

        [ObservableProperty]
        public partial int DataCountPerPage { get; set; } = 30;

        [ObservableProperty]
        public partial string DialogContainerToken { get; set; } = Guid.NewGuid().ToString();

        public ObservableCollection<string> States { get; } = new() { "全部", "待执行（含重试中）", "已放弃" };

        /// <summary>按钮键名 -> 权限编码 的映射，键名需与 BackgroundJobView 中 Visibility="{Binding BtnPerms[键名]}" 一致。</summary>
        private static readonly Dictionary<string, string> BtnPermissionMap = new()
        {
            { "Retry", AdminPermissions.BackgroundJobActions.Retry },
            { "Delete", AdminPermissions.BackgroundJobActions.Delete },
        };

        /// <summary>按钮可见性字典（XAML 中 Visibility="{Binding BtnPerms[键名]}"）。</summary>
        [ObservableProperty]
        public partial Dictionary<string, Visibility> BtnPerms { get; set; } = new();

        public BackgroundJobView Owner { get; private set; } = null!;

        public BackgroundJobVM(IAdminOpsAppService opsAppService, ILogger<BackgroundJobVM> logger)
        {
            _opsAppService = opsAppService;
            _logger = logger;
            BtnPerms = ButtonPermissionBuilder.Build(BtnPermissionMap);
        }

        internal async Task InitialAsync(BackgroundJobView owner)
        {
            Owner = owner;
            await LoadAsync();
        }

        [RelayCommand]
        private async Task SearchAsync()
        {
            PageIndex = 1;
            await LoadAsync();
        }

        [RelayCommand]
        private async Task ResetAsync()
        {
            JobName = string.Empty;
            SelectedStateIndex = 0;
            PageIndex = 1;
            await LoadAsync();
        }

        [RelayCommand]
        private async Task PageChangedAsync()
        {
            await LoadAsync();
        }

        [RelayCommand]
        private async Task RetryAsync(AdminBackgroundJobDto job)
        {
            if (job == null || MessageBox.Ask("确认把该作业放回队列重新执行？") != System.Windows.MessageBoxResult.OK)
            {
                return;
            }

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await _opsAppService.RetryBackgroundJobAsync(job.Id);
                Growl.Success("作业已放回队列");
                await LoadAsync();
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                ShowError(ex);
            }
            finally
            {
                loadDialog.Close();
            }
        }

        [RelayCommand]
        private async Task DeleteAsync(AdminBackgroundJobDto job)
        {
            if (job == null || MessageBox.Ask("确认把该作业从队列移除？") != System.Windows.MessageBoxResult.OK)
            {
                return;
            }

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await _opsAppService.DeleteBackgroundJobAsync(job.Id);
                Growl.Success("作业已从队列移除");
                await LoadAsync();
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                ShowError(ex);
            }
            finally
            {
                loadDialog.Close();
            }
        }

        private async Task LoadAsync()
        {
            bool? isAbandoned = SelectedStateIndex switch
            {
                1 => false,
                2 => true,
                _ => null
            };

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                var result = await _opsAppService.GetBackgroundJobsAsync(new GetAdminBackgroundJobsInput
                {
                    JobName = JobName,
                    IsAbandoned = isAbandoned,
                    SkipCount = (PageIndex - 1) * DataCountPerPage,
                    MaxResultCount = DataCountPerPage
                });
                TotalCount = result.TotalCount;
                Jobs = new ObservableCollection<AdminBackgroundJobDto>(result.Items);
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                ShowError(ex);
            }
            finally
            {
                loadDialog.Close();
            }
        }

        private static void ShowError(Exception ex)
        {
            if (ex is AbpRemoteCallException remote)
            {
                MessageBox.Error(string.IsNullOrWhiteSpace(remote.Message) ? remote.Details : remote.Message);
                return;
            }

            MessageBox.Error(ex.Message);
        }
    }
}
