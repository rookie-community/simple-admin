using Admin.Desktop.ViewModel.Identity.Users;
using Microsoft.Extensions.DependencyInjection;
using System.Windows;

namespace Admin.Desktop.View.Identity.Users
{
    /// <summary>
    /// 用户安全窗口（解锁 / 重置两步验证 / 外部登录 / 自定义声明 / 登录会话 / 组织单元）。
    /// </summary>
    public partial class UserSecurityView : Window
    {
        private readonly UserSecurityVM vm;

        public UserSecurityView(Guid userId)
        {
            InitializeComponent();
            vm = App.Current.Services.GetService<UserSecurityVM>()!;
            Loaded += async (s, e) =>
            {
                await vm.InitialAsync(this, userId);
            };
            DataContext = vm;
        }
    }
}
