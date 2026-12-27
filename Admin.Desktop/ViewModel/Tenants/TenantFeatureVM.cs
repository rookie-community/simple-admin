using Admin.Desktop.View.Tenants;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using Volo.Abp.DependencyInjection;
using Volo.Abp.FeatureManagement;
using Volo.Abp.Features;
using Volo.Abp.Http.Client;
using MessageBox = HandyControl.Controls.MessageBox;

namespace Admin.Desktop.ViewModel.Tenants
{
    /// <summary>
    /// 租户功能授权窗口（对应 Web 端「功能管理 → 租户功能」）。
    /// 读写走 ABP 免费模块 IFeatureAppService（providerName = "T"，providerKey = 租户 Id）。
    /// </summary>
    public partial class TenantFeatureVM : ObservableObject, ITransientDependency
    {
        private readonly IFeatureAppService _featureAppService;
        private readonly ILogger<TenantFeatureVM> _logger;
        private Guid _tenantId;

        [ObservableProperty]
        public partial string Title { get; set; } = "功能管理";

        [ObservableProperty]
        public partial ObservableCollection<FeatureItem> Features { get; set; } = new();

        [ObservableProperty]
        public partial string DialogContainerToken { get; set; } = Guid.NewGuid().ToString();

        public TenantFeatureView Owner { get; private set; } = null!;

        public TenantFeatureVM(IFeatureAppService featureAppService, ILogger<TenantFeatureVM> logger)
        {
            _featureAppService = featureAppService;
            _logger = logger;
        }

        internal async Task InitialAsync(TenantFeatureView owner, Guid tenantId, string tenantName)
        {
            Owner = owner;
            _tenantId = tenantId;
            Title = $"功能管理 - {tenantName}";

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                var result = await _featureAppService.GetAsync(
                    TenantFeatureValueProvider.ProviderName,
                    tenantId.ToString());

                Features = new ObservableCollection<FeatureItem>(
                    result.Groups.SelectMany(g => g.Features.Select(f => new FeatureItem
                    {
                        Name = f.Name,
                        DisplayName = string.IsNullOrWhiteSpace(f.DisplayName) ? f.Name : f.DisplayName!,
                        GroupName = string.IsNullOrWhiteSpace(g.DisplayName) ? g.Name : g.DisplayName,
                        IsSelected = string.Equals(f.Value, "true", StringComparison.OrdinalIgnoreCase)
                    })));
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
        private async Task SaveAsync()
        {
            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                var dto = new UpdateFeaturesDto
                {
                    Features = Features
                        .Where(f => !string.IsNullOrWhiteSpace(f.Name))
                        .Select(f => new UpdateFeatureDto
                        {
                            Name = f.Name,
                            Value = f.IsSelected ? "true" : "false"
                        })
                        .ToList()
                };

                await _featureAppService.UpdateAsync(
                    TenantFeatureValueProvider.ProviderName,
                    _tenantId.ToString(),
                    dto);

                Growl.Success("功能授权已保存");
                Owner.DialogResult = true;
                Owner.Close();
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
        private void Close()
        {
            Owner.Close();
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

    /// <summary>可勾选的功能项。</summary>
    public partial class FeatureItem : ObservableObject
    {
        public string Name { get; init; } = string.Empty;

        public string DisplayName { get; init; } = string.Empty;

        public string GroupName { get; init; } = string.Empty;

        [ObservableProperty]
        public partial bool IsSelected { get; set; }
    }
}
