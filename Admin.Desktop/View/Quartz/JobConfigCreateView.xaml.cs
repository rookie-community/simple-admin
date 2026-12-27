using Admin.Desktop.ViewModel.Quartz;
using Microsoft.Extensions.DependencyInjection;
using System.Windows;

namespace Admin.Desktop.View.Quartz
{
    /// <summary>
    /// JobConfigCreateView.xaml 的交互逻辑
    /// </summary>
    public partial class JobConfigCreateView : Window
    {
        private readonly JobConfigCreateVM vm;
        private bool _isInitialized;

        public JobConfigCreateView()
        {
            InitializeComponent();
            vm = App.Current.Services.GetService<JobConfigCreateVM>()!;
            Loaded += async (s, e) =>
            {
                if (_isInitialized)
                {
                    return;
                }
                _isInitialized = true;
                await vm.InitialAsync(this);
            };
            DataContext = vm;
        }
    }
}
