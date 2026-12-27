using Admin.Desktop.ViewModel.Identity.BackgroundJobs;
using Microsoft.Extensions.DependencyInjection;
using System.Windows.Controls;

namespace Admin.Desktop.View.Identity.BackgroundJobs
{
    /// <summary>
    /// 后台作业队列视图。
    /// </summary>
    public partial class BackgroundJobView : UserControl
    {
        private readonly BackgroundJobVM vm;
        private bool _isLoaded;

        public BackgroundJobView()
        {
            InitializeComponent();
            vm = App.Current.Services.GetService<BackgroundJobVM>() ?? throw new ArgumentNullException(nameof(BackgroundJobVM));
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
