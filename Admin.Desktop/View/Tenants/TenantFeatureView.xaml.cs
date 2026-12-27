using Admin.Desktop.ViewModel.Tenants;
using Microsoft.Extensions.DependencyInjection;
using System.Windows;

namespace Admin.Desktop.View.Tenants
{
    /// <summary>
    /// 租户功能授权窗口。
    /// </summary>
    public partial class TenantFeatureView : Window
    {
        private readonly TenantFeatureVM vm;

        public TenantFeatureView(Guid tenantId, string tenantName)
        {
            InitializeComponent();
            vm = App.Current.Services.GetService<TenantFeatureVM>()!;
            Loaded += async (s, e) =>
            {
                await vm.InitialAsync(this, tenantId, tenantName);
            };
            DataContext = vm;
        }
    }
}
