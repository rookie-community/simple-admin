using Admin.Desktop.ViewModel.Identity.ClaimTypes;
using Microsoft.Extensions.DependencyInjection;
using System.Windows.Controls;

namespace Admin.Desktop.View.Identity.ClaimTypes
{
    /// <summary>
    /// 声明类型管理视图。
    /// </summary>
    public partial class ClaimTypeView : UserControl
    {
        private readonly ClaimTypeVM vm;
        private bool _isLoaded;

        public ClaimTypeView()
        {
            InitializeComponent();
            vm = App.Current.Services.GetService<ClaimTypeVM>() ?? throw new ArgumentNullException(nameof(ClaimTypeVM));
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
