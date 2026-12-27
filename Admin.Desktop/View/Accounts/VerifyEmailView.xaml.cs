using Admin.Desktop.ViewModel.Accounts;
using Microsoft.Extensions.DependencyInjection;
using System.Windows;

namespace Admin.Desktop.View.Accounts
{
    /// <summary>
    /// 邮箱验证窗口（登录前使用）。
    /// </summary>
    public partial class VerifyEmailView : Window
    {
        private readonly VerifyEmailVM vm;

        public VerifyEmailView()
        {
            InitializeComponent();
            vm = App.Current.Services.GetService<VerifyEmailVM>()!;
            Loaded += (s, e) => vm.Initial(this);
            DataContext = vm;
        }
    }
}
