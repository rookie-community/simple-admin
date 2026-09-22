using Admin.Desktop.ViewModel.Identity.OrganizationUnits;
using Admin.OrganizationUnits;
using Microsoft.Extensions.DependencyInjection;
using System.Windows;
using System.Windows.Controls;

namespace Admin.Desktop.View.Identity.OrganizationUnits
{
    /// <summary>
    /// OrganizationUnitView.xaml 的交互逻辑
    /// </summary>
    public partial class OrganizationUnitView : UserControl
    {
        private readonly OrganizationUnitVM vm;
        private bool _isLoaded;

        public OrganizationUnitView()
        {
            InitializeComponent();
            vm = App.Current.Services.GetService<OrganizationUnitVM>()!;
            Loaded += async (s, e) =>
            {
                if (_isLoaded)
                {
                    // 避免重复加载数据
                    return;
                }
                _isLoaded = true;
                await vm.InitialAsync(this);
            };
            DataContext = vm;
        }

        /// <summary>
        /// 把指定机构在树上展开并选中（新增 / 编辑 / 删除后定位用）。
        /// 目标节点可能藏在折叠的分支里，所以向下查找时顺路展开父节点。
        /// </summary>
        public void SelectNode(Guid id)
        {
            OrganizationTree.UpdateLayout();

            foreach (var unit in OrganizationTree.Items)
            {
                var container = OrganizationTree.ItemContainerGenerator.ContainerFromItem(unit) as TreeViewItem;

                if (container != null && FindAndSelectNode(container, id))
                {
                    break;
                }
            }
        }

        private static bool FindAndSelectNode(TreeViewItem item, Guid id)
        {
            if (item.DataContext is OrganizationUnitDto unit && unit.Id == id)
            {
                item.IsSelected = true;
                item.BringIntoView();
                return true;
            }

            // 子节点容器要先展开才会生成
            item.IsExpanded = true;
            item.UpdateLayout();

            foreach (var child in item.Items)
            {
                if (item.ItemContainerGenerator.ContainerFromItem(child) is TreeViewItem childItem
                    && FindAndSelectNode(childItem, id))
                {
                    return true;
                }
            }

            return false;
        }

        private void TreeView_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            if (e.NewValue is OrganizationUnitDto selectedUnit)
            {
                vm.SelectedOrganizationUnit = selectedUnit;
            }
        }
    }
}
