using Admin.Desktop.ViewModel.Identity.ClaimTypes;
using Microsoft.Extensions.DependencyInjection;
using System.Windows;

namespace Admin.Desktop.View.Identity.ClaimTypes
{
    /// <summary>
    /// 新增声明类型对话框。
    /// </summary>
    public partial class ClaimTypeCreateView : Window
    {
        private readonly ClaimTypeCreateVM vm;
        private bool _isLoaded;

        public ClaimTypeCreateView()
        {
            InitializeComponent();
            vm = App.Current.Services.GetService<ClaimTypeCreateVM>()
                ?? throw new ArgumentNullException(nameof(ClaimTypeCreateVM));
            Loaded += (s, e) =>
            {
                if (_isLoaded)
                {
                    return;
                }
                _isLoaded = true;
                vm.Initial(this);
            };
            DataContext = vm;
        }
    }
}
