using Admin.Desktop.ViewModel.Quartz;
using Microsoft.Extensions.DependencyInjection;
using System.Windows.Controls;

namespace Admin.Desktop.View.Quartz
{
    /// <summary>
    /// QuartzView.xaml 的交互逻辑
    /// </summary>
    public partial class QuartzView : UserControl
    {
        private readonly QuartzVM vm;

        public QuartzView()
        {
            InitializeComponent();
            vm = App.Current.Services.GetService<QuartzVM>()!;
            Loaded += async (s, e) => await vm.InitialAsync(this);
            // 页面卸载时停止日志自动刷新定时器，避免泄漏 DispatcherTimer
            Unloaded += (s, e) => vm.StopTimer();
            DataContext = vm;
        }
    }
}
