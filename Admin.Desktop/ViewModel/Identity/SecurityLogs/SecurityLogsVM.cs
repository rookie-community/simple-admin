using Admin.Desktop.View.Identity.SecurityLogs;
using Admin.Security;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Http.Client;
using MessageBox = HandyControl.Controls.MessageBox;

namespace Admin.Desktop.ViewModel.Identity.SecurityLogs
{
    /// <summary>
    /// 全局安全日志（对应 Web 端 /Admin/SecurityLogs）。
    /// 走共享应用服务 IAdminOpsAppService（权限口径与 Web 一致：Admin.SecurityLogs）。
    /// </summary>
    public partial class SecurityLogsVM : ObservableObject, ITransientDependency
    {
        private readonly IAdminOpsAppService _opsAppService;
        private readonly ILogger<SecurityLogsVM> _logger;

        [ObservableProperty]
        public partial string UserName { get; set; } = string.Empty;

        [ObservableProperty]
        public partial string Action { get; set; } = string.Empty;

        [ObservableProperty]
        public partial ObservableCollection<AdminSecurityLogDto> Logs { get; set; } = new();

        [ObservableProperty]
        public partial int PageIndex { get; set; } = 1;

        [ObservableProperty]
        public partial long TotalCount { get; set; }

        [ObservableProperty]
        public partial int DataCountPerPage { get; set; } = 30;

        [ObservableProperty]
        public partial string DialogContainerToken { get; set; } = Guid.NewGuid().ToString();

        public SecurityLogsView Owner { get; private set; } = null!;

        public SecurityLogsVM(IAdminOpsAppService opsAppService, ILogger<SecurityLogsVM> logger)
        {
            _opsAppService = opsAppService;
            _logger = logger;
        }

        internal async Task InitialAsync(SecurityLogsView owner)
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
            UserName = string.Empty;
            Action = string.Empty;
            PageIndex = 1;
            await LoadAsync();
        }

        [RelayCommand]
        private async Task PageChangedAsync()
        {
            await LoadAsync();
        }

        private async Task LoadAsync()
        {
            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                var result = await _opsAppService.GetSecurityLogsAsync(new GetAdminSecurityLogsInput
                {
                    UserName = UserName,
                    Action = Action,
                    SkipCount = (PageIndex - 1) * DataCountPerPage,
                    MaxResultCount = DataCountPerPage
                });
                TotalCount = result.TotalCount;
                Logs = new ObservableCollection<AdminSecurityLogDto>(result.Items);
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
