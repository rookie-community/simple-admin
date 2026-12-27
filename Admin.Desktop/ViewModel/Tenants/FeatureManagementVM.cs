using Admin.Desktop.View.Tenants;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Http.Client;
using Volo.Abp.TenantManagement;
using MessageBox = HandyControl.Controls.MessageBox;

namespace Admin.Desktop.ViewModel.Tenants
{
    /// <summary>
    /// 功能管理（对应 Web 端 /Admin/Features）：按租户列出，打开「功能授权」弹窗维护租户级功能开关。
    /// 权限口径与 Web 一致：FeatureManagementPermissions.ManageHostFeatures。
    /// </summary>
    public partial class FeatureManagementVM : ObservableObject, ITransientDependency
    {
        private readonly ITenantAppService _tenantAppService;
        private readonly ILogger<FeatureManagementVM> _logger;

        [ObservableProperty]
        public partial string Filter { get; set; } = string.Empty;

        [ObservableProperty]
        public partial ObservableCollection<TenantDto> Tenants { get; set; } = new();

        [ObservableProperty]
        public partial int PageIndex { get; set; } = 1;

        [ObservableProperty]
        public partial long TotalCount { get; set; }

        [ObservableProperty]
        public partial int DataCountPerPage { get; set; } = 30;

        [ObservableProperty]
        public partial string DialogContainerToken { get; set; } = Guid.NewGuid().ToString();

        public FeatureManagementView Owner { get; private set; } = null!;

        public FeatureManagementVM(ITenantAppService tenantAppService, ILogger<FeatureManagementVM> logger)
        {
            _tenantAppService = tenantAppService;
            _logger = logger;
        }

        internal async Task InitialAsync(FeatureManagementView owner)
        {
            Owner = owner;
            await LoadWithDialogAsync();
        }

        [RelayCommand]
        private async Task SearchAsync()
        {
            PageIndex = 1;
            await LoadWithDialogAsync();
        }

        [RelayCommand]
        private async Task ResetAsync()
        {
            Filter = string.Empty;
            PageIndex = 1;
            await LoadWithDialogAsync();
        }

        [RelayCommand]
        private async Task PageChangedAsync()
        {
            await LoadWithDialogAsync();
        }

        /// <summary>功能授权弹窗（租户级功能开关，providerName = "T"）。</summary>
        [RelayCommand]
        private void ManageFeature(TenantDto tenant)
        {
            var view = new TenantFeatureView(tenant.Id, tenant.Name ?? string.Empty);
            view.ShowDialog();
        }

        private async Task LoadWithDialogAsync()
        {
            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                var result = await _tenantAppService.GetListAsync(new GetTenantsInput
                {
                    Filter = Filter,
                    SkipCount = (PageIndex - 1) * DataCountPerPage,
                    MaxResultCount = DataCountPerPage
                });
                TotalCount = result.TotalCount;
                Tenants = new ObservableCollection<TenantDto>(result.Items);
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
