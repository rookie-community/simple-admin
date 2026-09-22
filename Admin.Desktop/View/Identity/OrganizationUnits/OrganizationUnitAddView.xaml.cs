using Admin.Desktop.ViewModel.Identity.OrganizationUnits;
using Admin.OrganizationUnits;
using Microsoft.Extensions.DependencyInjection;
using System.Windows;

namespace Admin.Desktop.View.Identity.OrganizationUnits
{
    /// <summary>
    /// OrganizationUnitAddView.xaml 的交互逻辑。
    /// 新增根机构、新增子机构、编辑机构三个场景共用这一个窗口，由构造函数区分。
    /// </summary>
    public partial class OrganizationUnitAddView : Window
    {
        private readonly OrganizationUnitAddVM vm;
        private readonly OrganizationUnitDto? _parent;
        private readonly OrganizationUnitDto? _editing;

        /// <summary>新增根机构</summary>
        public OrganizationUnitAddView()
            : this(parent: null, editing: null)
        {
        }

        /// <summary>在指定机构下新增子机构</summary>
        public OrganizationUnitAddView(OrganizationUnitDto parent)
            : this(parent, editing: null)
        {
        }

        /// <summary>编辑已有机构</summary>
        public static OrganizationUnitAddView CreateForEdit(OrganizationUnitDto editing) => new(parent: null, editing: editing);

        private OrganizationUnitAddView(OrganizationUnitDto? parent, OrganizationUnitDto? editing)
        {
            InitializeComponent();
            _parent = parent;
            _editing = editing;
            vm = App.Current.Services.GetService<OrganizationUnitAddVM>()!;
            Loaded += (s, e) =>
            {
                vm.Initial(this, _parent, _editing);
            };
            DataContext = vm;
        }

        /// <summary>保存成功后的机构 Id；对话框未保存时为 null</summary>
        public Guid? SavedId => vm.SavedId;
    }
}
