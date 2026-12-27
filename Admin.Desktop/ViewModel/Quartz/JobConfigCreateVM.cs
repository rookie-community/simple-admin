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
    /// 新增任务配置对话框。
    /// </summary>
    public partial class JobConfigCreateVM : ObservableValidator, ITransientDependency
    {
        private readonly IJobAppService _jobAppService;
        private readonly ILogger<JobConfigCreateVM> _logger;

        private bool _isInitialized;
        private bool _suppressJobTypeChange;
        private string _lastDefaultCron = string.Empty;

        [Required(ErrorMessage = "任务名称不能为空")]
        [StringLength(64, ErrorMessage = "任务名称长度不能超过 64 个字符")]
        [RegularExpression("^[A-Za-z0-9_.-]+$", ErrorMessage = "任务名称只能包含字母、数字、下划线、中划线和点")]
        [ObservableProperty]
        public partial string JobName { get; set; } = string.Empty;

        [Required(ErrorMessage = "显示名称不能为空")]
        [StringLength(64, ErrorMessage = "显示名称长度不能超过 64 个字符")]
        [ObservableProperty]
        public partial string DisplayName { get; set; } = string.Empty;

        [Required(ErrorMessage = "任务分组不能为空")]
        [StringLength(64, ErrorMessage = "任务分组长度不能超过 64 个字符")]
        [RegularExpression("^[A-Za-z0-9_.-]+$", ErrorMessage = "任务分组只能包含字母、数字、下划线、中划线和点")]
        [ObservableProperty]
        public partial string JobGroup { get; set; } = "Default";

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

        public JobConfigCreateView Owner { get; private set; } = null!;

        public JobConfigCreateVM(IJobAppService jobAppService, ILogger<JobConfigCreateVM> logger)
        {
            _jobAppService = jobAppService;
            _logger = logger;
        }

        internal async Task InitialAsync(JobConfigCreateView owner)
        {
            Owner = owner;
            if (_isInitialized)
            {
                return;
            }
            _isInitialized = true;

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                var form = await _jobAppService.GetCreateFormAsync();
                _suppressJobTypeChange = true;
                try
                {
                    JobTypes = new ObservableCollection<JobTypeDto>(form.JobTypes);
                    JobName = form.JobName;
                    DisplayName = form.DisplayName;
                    JobGroup = string.IsNullOrWhiteSpace(form.JobGroup) ? "Default" : form.JobGroup;
                    IsEnabled = form.IsEnabled;

                    var firstJobType = JobTypes.FirstOrDefault();
                    JobType = firstJobType?.Value ?? string.Empty;
                    CronExpression = string.IsNullOrWhiteSpace(form.CronExpression)
                        ? firstJobType?.DefaultCron ?? string.Empty
                        : form.CronExpression;
                    JobTypeDescription = firstJobType?.Description ?? string.Empty;
                    _lastDefaultCron = firstJobType?.DefaultCron ?? string.Empty;
                }
                finally
                {
                    _suppressJobTypeChange = false;
                }
            }
            catch (AbpRemoteCallException abpRemoteCallException)
            {
                _logger.LogError(abpRemoteCallException, "初始化新增任务表单失败");
                var message = string.IsNullOrWhiteSpace(abpRemoteCallException.Details)
                    ? abpRemoteCallException.Message
                    : abpRemoteCallException.Details;
                MessageBox.Error(message, abpRemoteCallException.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "初始化新增任务表单失败");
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
                await _jobAppService.CreateAsync(new CreateJobConfigInput
                {
                    JobName = JobName.Trim(),
                    DisplayName = DisplayName.Trim(),
                    JobGroup = JobGroup.Trim(),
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
                _logger.LogError(abpRemoteCallException, "新增任务配置失败");
                var message = string.IsNullOrWhiteSpace(abpRemoteCallException.Details)
                    ? abpRemoteCallException.Message
                    : abpRemoteCallException.Details;
                MessageBox.Error(message, abpRemoteCallException.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "新增任务配置失败");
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
