using Admin.Desktop.View.Quartz;
using Admin.Jobs;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.ComponentModel.DataAnnotations;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Http.Client;
using MessageBox = HandyControl.Controls.MessageBox;

namespace Admin.Desktop.ViewModel.Quartz
{
    /// <summary>
    /// 编辑任务配置对话框（任务名称 / 分组为调度器 Key，创建后只读）。
    /// </summary>
    public partial class JobConfigEditVM : ObservableValidator, ITransientDependency
    {
        private readonly IJobAppService _jobAppService;
        private readonly ILogger<JobConfigEditVM> _logger;

        private Guid _jobConfigId;
        private bool _isInitialized;
        private bool _suppressJobTypeChange;
        private string _lastDefaultCron = string.Empty;

        [ObservableProperty]
        public partial string JobName { get; set; } = string.Empty;

        [ObservableProperty]
        public partial string JobGroup { get; set; } = string.Empty;

        [Required(ErrorMessage = "显示名称不能为空")]
        [StringLength(64, ErrorMessage = "显示名称长度不能超过 64 个字符")]
        [ObservableProperty]
        public partial string DisplayName { get; set; } = string.Empty;

        [ObservableProperty]
        public partial string JobType { get; set; } = string.Empty;

        [Required(ErrorMessage = "Cron 表达式不能为空")]
        [StringLength(128, ErrorMessage = "Cron 表达式长度不能超过 128 个字符")]
        [ObservableProperty]
        public partial string CronExpression { get; set; } = string.Empty;

        [StringLength(256, ErrorMessage = "说明长度不能超过 256 个字符")]
        [ObservableProperty]
        public partial string Description { get; set; } = string.Empty;

        [ObservableProperty]
        public partial bool IsEnabled { get; set; } = true;

        [ObservableProperty]
        public partial ObservableCollection<JobTypeDto> JobTypes { get; set; } = new();

        /// <summary>当前选中作业类型的说明，供表单提示。</summary>
        [ObservableProperty]
        public partial string JobTypeDescription { get; set; } = string.Empty;

        [ObservableProperty]
        public partial string DialogContainerToken { get; set; } = Guid.NewGuid().ToString();

        public JobConfigEditView Owner { get; private set; } = null!;

        public JobConfigEditVM(IJobAppService jobAppService, ILogger<JobConfigEditVM> logger)
        {
            _jobAppService = jobAppService;
            _logger = logger;
        }

        internal async Task InitialAsync(JobConfigEditView owner, Guid jobConfigId)
        {
            Owner = owner;
            _jobConfigId = jobConfigId;
            if (_isInitialized)
            {
                return;
            }
            _isInitialized = true;

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                var form = await _jobAppService.GetEditFormAsync(jobConfigId);
                if (form is null)
                {
                    MessageBox.Warning("任务不存在或已被删除");
                    Owner.Close();
                    return;
                }

                _suppressJobTypeChange = true;
                try
                {
                    JobTypes = new ObservableCollection<JobTypeDto>(form.JobTypes);
                    JobName = form.JobName;
                    JobGroup = form.JobGroup;
                    DisplayName = form.DisplayName;
                    JobType = form.JobType;
                    CronExpression = form.CronExpression;
                    Description = form.Description ?? string.Empty;
                    IsEnabled = form.IsEnabled;
                    JobTypeDescription = JobTypes.FirstOrDefault(x => x.Value == form.JobType)?.Description ?? string.Empty;
                    _lastDefaultCron = JobTypes.FirstOrDefault(x => x.Value == form.JobType)?.DefaultCron ?? string.Empty;
                }
                finally
                {
                    _suppressJobTypeChange = false;
                }
            }
            catch (AbpRemoteCallException abpRemoteCallException)
            {
                _logger.LogError(abpRemoteCallException, "加载任务配置编辑数据失败");
                var message = string.IsNullOrWhiteSpace(abpRemoteCallException.Details)
                    ? abpRemoteCallException.Message
                    : abpRemoteCallException.Details;
                MessageBox.Error(message, abpRemoteCallException.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "加载任务配置编辑数据失败");
                MessageBox.Error(ex.Message);
            }
            finally
            {
                loadDialog.Close();
            }
        }

        /// <summary>切换作业类型时同步说明，并在用户未自定义 Cron 时自动填入该类型默认 Cron。</summary>
        partial void OnJobTypeChanged(string value)
        {
            if (_suppressJobTypeChange)
            {
                return;
            }
            var selected = JobTypes.FirstOrDefault(x => x.Value == value);
            JobTypeDescription = selected?.Description ?? string.Empty;
            if (selected != null
                && (string.IsNullOrWhiteSpace(CronExpression) || CronExpression == _lastDefaultCron))
            {
                CronExpression = selected.DefaultCron;
            }
            _lastDefaultCron = selected?.DefaultCron ?? string.Empty;
        }

        [RelayCommand]
        private async Task SaveAsync()
        {
            ValidateAllProperties();
            if (HasErrors)
            {
                MessageBox.Warning(GetErrors().FirstOrDefault()?.ErrorMessage ?? "请检查输入项");
                return;
            }
            if (string.IsNullOrWhiteSpace(JobType))
            {
                MessageBox.Warning("请选择作业类型");
                return;
            }

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await _jobAppService.UpdateAsync(new UpdateJobConfigInput
                {
                    Id = _jobConfigId,
                    DisplayName = DisplayName.Trim(),
                    JobType = JobType,
                    CronExpression = CronExpression.Trim(),
                    Description = string.IsNullOrWhiteSpace(Description) ? null : Description.Trim(),
                    IsEnabled = IsEnabled,
                });
                Owner.DialogResult = true;
                Owner.Close();
            }
            catch (AbpRemoteCallException abpRemoteCallException)
            {
                _logger.LogError(abpRemoteCallException, "编辑任务配置失败");
                var message = string.IsNullOrWhiteSpace(abpRemoteCallException.Details)
                    ? abpRemoteCallException.Message
                    : abpRemoteCallException.Details;
                MessageBox.Error(message, abpRemoteCallException.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "编辑任务配置失败");
                MessageBox.Error(ex.Message);
            }
            finally
            {
                loadDialog.Close();
            }
        }

        [RelayCommand]
        private void Cancel()
        {
            Owner.Close();
        }
    }
}
