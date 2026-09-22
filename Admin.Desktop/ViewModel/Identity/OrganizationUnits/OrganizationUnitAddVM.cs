using Admin.Desktop.View.Identity.OrganizationUnits;
using Admin.OrganizationUnits;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using HandyControl.Controls;
using Microsoft.Extensions.Logging;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Http.Client;

namespace Admin.Desktop.ViewModel.Identity.OrganizationUnits
{
    /// <summary>
    /// 机构对话框（新增 / 编辑共用）。
    /// 没有编辑目标时是新增：有上级就在该机构下建子机构，没有上级就是根机构；
    /// 有编辑目标时回填名称并调用更新接口，上级保持原样。
    /// </summary>
    public partial class OrganizationUnitAddVM : ObservableObject, ITransientDependency
    {
        private readonly IOrganizationUnitAppService _organizationUnitAppService;
        private readonly ILogger<OrganizationUnitAddVM> _logger;

        /// <summary>编辑的机构 Id；为空表示新增</summary>
        private Guid? _editingId;

        /// <summary>上级机构 Id；为空表示顶级机构</summary>
        private Guid? _parentId;

        [ObservableProperty]
        public partial string DisplayName { get; set; } = string.Empty;

        [ObservableProperty]
        public partial string DialogContainerToken { get; set; } = Guid.NewGuid().ToString();

        /// <summary>保存成功后的机构 Id，调用方据此在树上定位到新节点</summary>
        public Guid? SavedId { get; private set; }

        public OrganizationUnitAddView Owner { get; private set; } = null!;

        public OrganizationUnitAddVM(IOrganizationUnitAppService organizationUnitAppService, ILogger<OrganizationUnitAddVM> logger)
        {
            _organizationUnitAppService = organizationUnitAppService;
            _logger = logger;
        }

        /// <summary>
        /// 初始化对话框。editing 不为空表示编辑（此时忽略 parent）；
        /// 否则为新增，parent 为空表示根机构。
        /// </summary>
        internal void Initial(OrganizationUnitAddView owner, OrganizationUnitDto? parent, OrganizationUnitDto? editing)
        {
            Owner = owner;

            if (editing is not null)
            {
                _editingId = editing.Id;
                _parentId = editing.ParentId;
                DisplayName = editing.DisplayName;
                Owner.Title = $"编辑机构 - {editing.DisplayName}";
                return;
            }

            _parentId = parent?.Id;
            Owner.Title = parent is null ? "添加根机构" : $"在「{parent.DisplayName}」下添加机构";
        }

        [RelayCommand]
        private async Task SaveAsync()
        {
            var displayName = DisplayName.Trim();

            if (string.IsNullOrWhiteSpace(displayName))
            {
                MessageBox.Warning("请输入机构名称");
                return;
            }

            var loadDialog = Dialog.Show<LoadingCircle>(DialogContainerToken);
            try
            {
                // 编辑时 ParentId 传原值，接口内部发现没变就不会触发移动
                var saved = _editingId is null
                    ? await _organizationUnitAppService.CreateAsync(new CreateOrganizationUnitInput
                    {
                        ParentId = _parentId,
                        DisplayName = displayName,
                        SortOrder = 0,
                    })
                    : await _organizationUnitAppService.UpdateAsync(new UpdateOrganizationUnitInput
                    {
                        Id = _editingId.Value,
                        DisplayName = displayName,
                        ParentId = _parentId,
                    });

                SavedId = saved.Id;
                Owner.DialogResult = true;
                Owner.Close();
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
        private void Cancel()
        {
            Owner.Close();
        }
    }
}
