using Admin.Desktop.ViewModel.Identity.ClaimTypes;
using Admin.Security;
using Microsoft.Extensions.DependencyInjection;
using System.Windows;

namespace Admin.Desktop.View.Identity.ClaimTypes
{
    /// <summary>
    /// 编辑声明类型对话框。
    /// </summary>
    public partial class ClaimTypeEditView : Window
    {
        private readonly ClaimTypeEditVM vm;
        private readonly AdminClaimTypeDto _item;
        private bool _isLoaded;

        public ClaimTypeEditView(AdminClaimTypeDto item)
        {
            InitializeComponent();
            _item = item;
            vm = App.Current.Services.GetService<ClaimTypeEditVM>()
                ?? throw new ArgumentNullException(nameof(ClaimTypeEditVM));
            Loaded += (s, e) =>
            {
                if (_isLoaded)
                {
                    return;
                }
                _isLoaded = true;
                vm.Initial(this, _item);
            };
            DataContext = vm;
        }
    }
}
