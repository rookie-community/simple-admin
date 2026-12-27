using Admin.Desktop.ViewModel.Quartz;
using Microsoft.Extensions.DependencyInjection;
using System.Windows;

namespace Admin.Desktop.View.Quartz
{
    /// <summary>
    /// JobConfigEditView.xaml 的交互逻辑
    /// </summary>
    public partial class JobConfigEditView : Window
    {
        private readonly JobConfigEditVM vm;
        private readonly Guid _jobConfigId;
        private bool _isInitialized;

        public JobConfigEditView(Guid jobConfigId)
        {
            InitializeComponent();
            _jobConfigId = jobConfigId;
            vm = App.Current.Services.GetService<JobConfigEditVM>()!;
            Loaded += async (s, e) =>
            {
                if (_isInitialized)
                {
                    return;
                }
                _isInitialized = true;
                await vm.InitialAsync(this, _jobConfigId);
            };
            DataContext = vm;
        }
    }
}
