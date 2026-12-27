using Admin.Desktop.ViewModel.Tenants;
using Microsoft.Extensions.DependencyInjection;
using System.Windows.Controls;

namespace Admin.Desktop.View.Tenants
{
    /// <summary>
    /// 功能管理视图（租户列表 + 功能授权弹窗）。
    /// </summary>
    public partial class FeatureManagementView : UserControl
    {
        private readonly FeatureManagementVM vm;
        private bool _isLoaded;

        public FeatureManagementView()
        {
            InitializeComponent();
            vm = App.Current.Services.GetService<FeatureManagementVM>()!;
            Loaded += async (s, e) =>
            {
                if (_isLoaded)
                {
                    return;
                }
                _isLoaded = true;
                await vm.InitialAsync(this);
            };
            DataContext = vm;
        }
    }
}
