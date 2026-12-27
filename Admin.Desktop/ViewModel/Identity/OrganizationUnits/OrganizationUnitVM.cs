using Admin.Desktop.Tools;
using Admin.Desktop.View.Identity.OrganizationUnits;
using Admin.OrganizationUnits;
using Admin.Permissions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using Microsoft.Extensions.Logging;
using System.Collections.ObjectModel;
using System.Windows;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Http.Client;
using Volo.Abp.Validation;
using MessageBox = HandyControl.Controls.MessageBox;

namespace Admin.Desktop.ViewModel.Identity.OrganizationUnits
{
    public partial class OrganizationUnitVM : ObservableObject, ITransientDependency
    {
        private readonly IOrganizationUnitAppService _organizationUnitAppService;
        private readonly ILogger<OrganizationUnitVM> _logger;

        // 由代码定位选中项时置为 true，跳过变更通知里的自动加载，避免重复请求
        private bool _suppressSelectionChanged;

        [ObservableProperty]
        public partial ObservableCollection<OrganizationUnitDto> OrganizationUnits { get; set; } = new ObservableCollection<OrganizationUnitDto>();

        [ObservableProperty]
        public partial OrganizationUnitDto? SelectedOrganizationUnit { get; set; }

        [ObservableProperty]
        public partial int UserPageIndex { get; set; } = 1;

        [ObservableProperty]
        public partial long UserTotalCount { get; set; }

        [ObservableProperty]
        public partial int UserDataCountPerPage { get; set; } = 30;

        [ObservableProperty]
        public partial ObservableCollection<OrganizationUnitMemberDto> Users { get; set; } = new ObservableCollection<OrganizationUnitMemberDto>();

        [ObservableProperty]
        public partial int RolePageIndex { get; set; } = 1;

        [ObservableProperty]
        public partial long RoleTotalCount { get; set; }

        [ObservableProperty]
        public partial int RoleDataCountPerPage { get; set; } = 30;

        [ObservableProperty]
        public partial ObservableCollection<OrganizationUnitRoleItemDto> Roles { get; set; } = new ObservableCollection<OrganizationUnitRoleItemDto>();

        [ObservableProperty]
        public partial string DialogContainerToken { get; set; } = Guid.NewGuid().ToString();

        public OrganizationUnitView Owner { get; private set; } = null!;

        /// <summary>按钮键名 -> 权限编码 的映射，键名需与 OrganizationUnitView 中 Visibility="{Binding BtnPerms[键名]}" 一致。</summary>
        private static readonly Dictionary<string, string> BtnPermissionMap = new()
        {
            { "AddRoot", AdminPermissions.OrganizationUnitActions.Create },
            { "AddChild", AdminPermissions.OrganizationUnitActions.Create },
            { "Edit", AdminPermissions.OrganizationUnitActions.Update },
            { "Delete", AdminPermissions.OrganizationUnitActions.Delete },
            { "AddMember", AdminPermissions.OrganizationUnitActions.ManageMembers },
            { "DeleteMember", AdminPermissions.OrganizationUnitActions.ManageMembers },
            { "AddRole", AdminPermissions.OrganizationUnitActions.ManageMembers },
            { "DeleteRole", AdminPermissions.OrganizationUnitActions.ManageMembers },
        };

        /// <summary>按钮可见性字典（XAML 中 Visibility="{Binding BtnPerms[键名]}"）。</summary>
        [ObservableProperty]
        public partial Dictionary<string, Visibility> BtnPerms { get; set; } = new();

        public OrganizationUnitVM(IOrganizationUnitAppService organizationUnitAppService, ILogger<OrganizationUnitVM> logger)
        {
            this._organizationUnitAppService = organizationUnitAppService;
            _logger = logger;
            BtnPerms = ButtonPermissionBuilder.Build(BtnPermissionMap);
        }

        internal async Task InitialAsync(OrganizationUnitView owner)
        {
            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                Owner = owner;
                await LoadOrganizationUnitsAsync();
            }
            catch (AbpRemoteCallException abpRemoteCallException)
            {
                _logger.LogException(abpRemoteCallException);
                MessageBox.Error(abpRemoteCallException.Details, abpRemoteCallException.Message);
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                MessageBox.Error(ex.Message);
            }
            finally
            {
                loadDialog.Close();
            }
        }

        [RelayCommand]
        private async Task SearchAsync()
        {
            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await LoadOrganizationUnitsAsync();
            }
            catch (AbpValidationException abpEx)
            {
                _logger.LogException(abpEx);
                var errorMessages = abpEx.ValidationErrors.Select(x => x.ErrorMessage);
                MessageBox.Error(string.Join('.', errorMessages), abpEx.Message);
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                MessageBox.Error(ex.Message);
            }
            finally
            {
                loadDialog.Close();
            }
        }

        [RelayCommand]
        private async Task AddRootAsync()
        {
            await ShowEditorAsync(new OrganizationUnitAddView());
        }

        [RelayCommand]
        private async Task AddChildAsync(OrganizationUnitDto parent)
        {
            if (parent is null)
            {
                MessageBox.Warning("请先选择上级机构");
                return;
            }

            await ShowEditorAsync(new OrganizationUnitAddView(parent));
        }

        [RelayCommand]
        private async Task EditAsync(OrganizationUnitDto organizationUnit)
        {
            if (organizationUnit is null)
            {
                MessageBox.Warning("请先选择要编辑的机构");
                return;
            }

            await ShowEditorAsync(OrganizationUnitAddView.CreateForEdit(organizationUnit));
        }

        [RelayCommand]
        private async Task DeleteAsync(OrganizationUnitDto organizationUnit)
        {
            if (organizationUnit is null)
            {
                MessageBox.Warning("请先选择要删除的机构");
                return;
            }

            var result = MessageBox.Ask($"确认删除机构【{organizationUnit.DisplayName}】？其下级机构会一并删除。");
            if (result != MessageBoxResult.OK)
            {
                return;
            }

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                await _organizationUnitAppService.DeleteAsync(organizationUnit.Id);
                await LoadOrganizationUnitsAsync();

                // 删除后回到上级机构；删除的是根机构时清空右侧列表
                await SelectOrganizationUnitAsync(organizationUnit.ParentId);
                Growl.Success("删除成功");
            }
            catch (AbpRemoteCallException abpRemoteCallException)
            {
                _logger.LogException(abpRemoteCallException);
                MessageBox.Error(abpRemoteCallException.Details, abpRemoteCallException.Message);
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                MessageBox.Error(ex.Message);
            }
            finally
            {
                loadDialog.Close();
            }
        }

        [RelayCommand]
        private async Task AddMemberAsync()
        {
            try
            {
                if (SelectedOrganizationUnit == null)
                {
                    MessageBox.Warning("请先选择组织机构");
                    return;
                }
                var view = new OrganizationUnitAddUserView(SelectedOrganizationUnit.Id);
                var result = view.ShowDialog();
                if (result == true)
                {
                    Growl.Success("添加成功");
                    UserPageIndex = 1;
                    await LoadUsersAsync();
                }
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                MessageBox.Error(ex.Message);
            }
        }

        [RelayCommand]
        private async Task DeleteMemberAsync(OrganizationUnitMemberDto user)
        {
            Dialog? loadDialog = null;
            try
            {
                if (SelectedOrganizationUnit == null)
                {
                    MessageBox.Warning("请先选择组织机构");
                    return;
                }
                var result = MessageBox.Ask($"确认从机构中移除用户【{user.UserName}】？");
                if (result != MessageBoxResult.OK)
                {
                    return;
                }
                loadDialog = Dialog.Show<LoadingCircle>();
                await _organizationUnitAppService.RemoveUsersAsync(new UpdateOrganizationUnitMembersInput
                {
                    OrganizationUnitId = SelectedOrganizationUnit.Id,
                    Ids = new[] { user.Id }
                });
                await LoadUsersAsync();
                Growl.Success("移除成功");
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                MessageBox.Error(ex.Message);
            }
            finally
            {
                loadDialog?.Close();
            }
        }

        [RelayCommand]
        private async Task AddRoleAsync()
        {
            try
            {
                if (SelectedOrganizationUnit == null)
                {
                    MessageBox.Warning("请先选择组织机构");
                    return;
                }
                var view = new OrganizationUnitAddRoleView(SelectedOrganizationUnit.Id);
                var result = view.ShowDialog();
                if (result == true)
                {
                    Growl.Success("添加成功");
                    RolePageIndex = 1;
                    await LoadRolesAsync();
                }
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                MessageBox.Error(ex.Message);
            }
        }

        [RelayCommand]
        private async Task DeleteRoleAsync(OrganizationUnitRoleItemDto role)
        {
            Dialog? loadDialog = null;
            try
            {
                if (SelectedOrganizationUnit == null)
                {
                    MessageBox.Warning("请先选择组织机构");
                    return;
                }
                var result = MessageBox.Ask($"确认从机构中移除角色【{role.Name}】？");
                if (result != MessageBoxResult.OK)
                {
                    return;
                }
                loadDialog = Dialog.Show<LoadingCircle>();
                await _organizationUnitAppService.RemoveRolesAsync(new UpdateOrganizationUnitMembersInput
                {
                    OrganizationUnitId = SelectedOrganizationUnit.Id,
                    Ids = new[] { role.Id }
                });
                await LoadRolesAsync();
                Growl.Success("移除成功");
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                MessageBox.Error(ex.Message);
            }
            finally
            {
                loadDialog?.Close();
            }
        }

        [RelayCommand]
        private async Task UserPageChangedAsync()
        {
            await LoadUsersAsync();
        }

        [RelayCommand]
        private async Task RolePageChangedAsync()
        {
            await LoadRolesAsync();
        }

        partial void OnSelectedOrganizationUnitChanged(OrganizationUnitDto? value)
        {
            // 代码里定位选中项时（SelectOrganizationUnitAsync）由它自己统一刷新，避免同一份数据拉两次
            if (_suppressSelectionChanged || value == null)
            {
                return;
            }

            UserPageIndex = 1;
            RolePageIndex = 1;
            _ = LoadUsersAsync();
            _ = LoadRolesAsync();
        }

        /// <summary>打开机构新增 / 编辑对话框；保存成功后刷新树并定位到该机构。</summary>
        private async Task ShowEditorAsync(OrganizationUnitAddView view)
        {
            try
            {
                if (view.ShowDialog() != true)
                {
                    return;
                }

                await LoadOrganizationUnitsAsync();
                await SelectOrganizationUnitAsync(view.SavedId);
                Growl.Success("保存成功");
            }
            catch (AbpRemoteCallException abpRemoteCallException)
            {
                _logger.LogException(abpRemoteCallException);
                MessageBox.Error(abpRemoteCallException.Details, abpRemoteCallException.Message);
            }
            catch (Exception ex)
            {
                _logger.LogException(ex);
                MessageBox.Error(ex.Message);
            }
        }

        /// <summary>
        /// 树重建后重新定位选中项：找到目标机构就选中并刷新右侧两张表，
        /// 找不到（例如机构刚被删除）则清空选中与右侧列表。
        /// </summary>
        private async Task SelectOrganizationUnitAsync(Guid? organizationUnitId)
        {
            var target = organizationUnitId is null
                ? null
                : FindOrganizationUnit(OrganizationUnits, organizationUnitId.Value);

            _suppressSelectionChanged = true;
            try
            {
                SelectedOrganizationUnit = target;
            }
            finally
            {
                _suppressSelectionChanged = false;
            }

            if (target != null)
            {
                // 树重建后节点容器是新的，让视图把该节点展开并选中
                Owner.SelectNode(target.Id);
            }

            UserPageIndex = 1;
            RolePageIndex = 1;
            await LoadUsersAsync();
            await LoadRolesAsync();
        }

        private static OrganizationUnitDto? FindOrganizationUnit(IEnumerable<OrganizationUnitDto> units, Guid id)
        {
            foreach (var unit in units)
            {
                if (unit.Id == id)
                {
                    return unit;
                }

                var found = FindOrganizationUnit(unit.Children, id);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }

        private async Task LoadOrganizationUnitsAsync()
        {
            var result = await _organizationUnitAppService.GetListAsync(new GetOrganizationUnitsInput
            {
                // TODO: 添加过滤条件支持
            });
            OrganizationUnits = new ObservableCollection<OrganizationUnitDto>(result.Items);
        }

        private async Task LoadUsersAsync()
        {
            if (SelectedOrganizationUnit == null)
            {
                Users = new ObservableCollection<OrganizationUnitMemberDto>();
                UserTotalCount = 0;
                return;
            }

            var result = await _organizationUnitAppService.GetUsersAsync(new GetOrganizationUnitMembersInput
            {
                OrganizationUnitId = SelectedOrganizationUnit.Id,
                SkipCount = (UserPageIndex - 1) * UserDataCountPerPage,
                MaxResultCount = UserDataCountPerPage
            });
            UserTotalCount = result.TotalCount;
            Users = new ObservableCollection<OrganizationUnitMemberDto>(result.Items);
        }

        private async Task LoadRolesAsync()
        {
            if (SelectedOrganizationUnit == null)
            {
                Roles = new ObservableCollection<OrganizationUnitRoleItemDto>();
                RoleTotalCount = 0;
                return;
            }

            var result = await _organizationUnitAppService.GetRolesAsync(new GetOrganizationUnitMembersInput
            {
                OrganizationUnitId = SelectedOrganizationUnit.Id,
                SkipCount = (RolePageIndex - 1) * RoleDataCountPerPage,
                MaxResultCount = RoleDataCountPerPage
            });
            RoleTotalCount = result.TotalCount;
            Roles = new ObservableCollection<OrganizationUnitRoleItemDto>(result.Items);
        }
    }
}
