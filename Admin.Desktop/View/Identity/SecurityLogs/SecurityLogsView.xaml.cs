using Admin.Desktop.ViewModel.Identity.SecurityLogs;
using Microsoft.Extensions.DependencyInjection;
using System.Windows.Controls;

namespace Admin.Desktop.View.Identity.SecurityLogs
{
    /// <summary>
    /// 全局安全日志视图。
    /// </summary>
    public partial class SecurityLogsView : UserControl
    {
        private readonly SecurityLogsVM vm;
        private bool _isLoaded;

        public SecurityLogsView()
        {
            InitializeComponent();
            vm = App.Current.Services.GetService<SecurityLogsVM>() ?? throw new ArgumentNullException(nameof(SecurityLogsVM));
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
