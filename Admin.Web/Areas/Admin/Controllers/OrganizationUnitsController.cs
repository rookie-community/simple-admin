using Admin.Permissions;
using Admin.OrganizationUnits;
using Admin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Identity;

namespace Admin.Web.Areas.Admin.Controllers;

/// <summary>
/// 组织架构。
/// 左侧是机构树（工具栏的新增 / 编辑 / 删除按钮作用在选中的节点上），
/// 右侧是所选机构下的成员与角色两张表；所有编辑动作都以 iframe 弹层 + 独立表单页完成。
/// </summary>
[Area("Admin")]
[Authorize(AdminPermissions.OrganizationUnits)]
public class OrganizationUnitsController : AbpController
{
    private readonly IOrganizationUnitAppService _organizationUnitAppService;
    private readonly IPermissionChecker _permissionChecker;

    public OrganizationUnitsController(
        IOrganizationUnitAppService organizationUnitAppService,
        IPermissionChecker permissionChecker)
    {
        _organizationUnitAppService = organizationUnitAppService;
        _permissionChecker = permissionChecker;
    }

    public async Task<IActionResult> Index()
    {
        return View(new OrganizationUnitIndexViewModel
        {
            CanCreate = await _permissionChecker.IsGrantedAsync(AdminPermissions.OrganizationUnitActions.Create),
            CanUpdate = await _permissionChecker.IsGrantedAsync(AdminPermissions.OrganizationUnitActions.Update),
            CanDelete = await _permissionChecker.IsGrantedAsync(AdminPermissions.OrganizationUnitActions.Delete),
            CanManageMembers = await _permissionChecker.IsGrantedAsync(AdminPermissions.OrganizationUnitActions.ManageMembers)
        });
    }

    /// <summary>机构树数据（供左侧 layui tree 渲染）。</summary>
    [HttpGet]
    public async Task<LayuiResult> GetTree(string? filter = null)
    {
        var result = await _organizationUnitAppService.GetListAsync(new GetOrganizationUnitsInput
        {
            Filter = filter,
            Sorting = nameof(OrganizationUnit.Code)
        });

        return LayuiResult.OkData(ToTreeNodes(result.Items, 0));
    }

    /// <summary>所选机构的成员（用户）列表。</summary>
    [HttpGet]
    public async Task<LayuiResult> GetMembers(OrganizationUnitMemberQueryInput input)
    {
        var result = await _organizationUnitAppService.GetUsersAsync(ToMemberInput(input));

        return LayuiResult.OkTable(result.TotalCount, result.Items);
    }

    /// <summary>所选机构的角色列表。</summary>
    [HttpGet]
    public async Task<LayuiResult> GetRoles(OrganizationUnitMemberQueryInput input)
    {
        var result = await _organizationUnitAppService.GetRolesAsync(ToMemberInput(input));

        return LayuiResult.OkTable(result.TotalCount, result.Items);
    }

    /// <summary>新增机构表单页；parentId 为左侧树上当前选中的节点（可作为默认上级）。</summary>
    [HttpGet]
    [Authorize(AdminPermissions.OrganizationUnitActions.Create)]
    public async Task<IActionResult> Create(Guid? parentId = null)
    {
        var model = new OrganizationUnitFormDto
        {
            ParentId = parentId,
            DefaultParentId = parentId,
            Options = await GetParentOptionsAsync()
        };

        return View(model);
    }

    /// <summary>编辑机构表单页。</summary>
    [HttpGet]
    [Authorize(AdminPermissions.OrganizationUnitActions.Update)]
    public async Task<IActionResult> Edit(Guid id)
    {
        var organizationUnit = await _organizationUnitAppService.GetAsync(id);

        var model = new OrganizationUnitFormDto
        {
            Id = organizationUnit.Id,
            DisplayName = organizationUnit.DisplayName,
            ParentId = organizationUnit.ParentId,
            DefaultParentId = organizationUnit.ParentId,
            // 与新增弹框用同一份完整机构树，差别只是这里的 ParentId 用于默认选中
            Options = await GetParentOptionsAsync()
        };

        return View(model);
    }

    /// <summary>添加成员 / 角色的选择页。</summary>
    [HttpGet]
    [Authorize(AdminPermissions.OrganizationUnitActions.ManageMembers)]
    public async Task<IActionResult> Picker(Guid id, string mode = OrganizationUnitPickerMode.Users, string? filter = null)
    {
        var organizationUnit = await _organizationUnitAppService.GetAsync(id);
        var isRoleMode = string.Equals(mode, OrganizationUnitPickerMode.Roles, StringComparison.OrdinalIgnoreCase);

        var model = new OrganizationUnitPickerFormDto
        {
            OrganizationUnitId = organizationUnit.Id,
            DisplayName = organizationUnit.DisplayName,
            Mode = isRoleMode ? OrganizationUnitPickerMode.Roles : OrganizationUnitPickerMode.Users,
            Items = isRoleMode
                ? await GetRoleCandidatesAsync(id, filter)
                : await GetUserCandidatesAsync(id, filter)
        };

        return View(model);
    }

    /// <summary>新增机构。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(AdminPermissions.OrganizationUnitActions.Create)]
    public async Task<LayuiResult> Create(OrganizationUnitSaveInput input)
    {
        var created = await _organizationUnitAppService.CreateAsync(new CreateOrganizationUnitInput
        {
            DisplayName = input.DisplayName,
            ParentId = input.ParentId
        });

        return LayuiResult.OkData(new { id = created.Id }, "机构创建成功");
    }

    /// <summary>编辑机构（改名 / 调整上级）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(AdminPermissions.OrganizationUnitActions.Update)]
    public async Task<LayuiResult> Update(OrganizationUnitSaveInput input)
    {
        if (!input.Id.HasValue)
        {
            return LayuiResult.Error("缺少机构 Id");
        }

        await _organizationUnitAppService.UpdateAsync(new UpdateOrganizationUnitInput
        {
            Id = input.Id.Value,
            DisplayName = input.DisplayName,
            ParentId = input.ParentId
        });

        return LayuiResult.Ok("机构已更新");
    }

    /// <summary>删除机构（其下子机构会一并删除）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(AdminPermissions.OrganizationUnitActions.Delete)]
    public async Task<LayuiResult> Delete(Guid id)
    {
        if (id == Guid.Empty)
        {
            return LayuiResult.Error("请先选择要删除的机构");
        }

        await _organizationUnitAppService.DeleteAsync(id);

        return LayuiResult.Ok("机构已删除");
    }

    /// <summary>批量把选中的成员 / 角色加入机构。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(AdminPermissions.OrganizationUnitActions.ManageMembers)]
    public async Task<LayuiResult> AddMembers(OrganizationUnitMemberActionInput input)
    {
        if (input.Ids is null || input.Ids.Length == 0)
        {
            return LayuiResult.Error("请先勾选要添加的项");
        }

        var payload = new UpdateOrganizationUnitMembersInput
        {
            OrganizationUnitId = input.OrganizationUnitId,
            Ids = input.Ids
        };

        if (IsRoleMode(input.Mode))
        {
            await _organizationUnitAppService.AddRolesAsync(payload);
            return LayuiResult.Ok($"已添加 {input.Ids.Length} 个角色");
        }

        await _organizationUnitAppService.AddUsersAsync(payload);
        return LayuiResult.Ok($"已添加 {input.Ids.Length} 个成员");
    }

    /// <summary>批量移除机构下的成员 / 角色。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(AdminPermissions.OrganizationUnitActions.ManageMembers)]
    public async Task<LayuiResult> RemoveMembers(OrganizationUnitMemberActionInput input)
    {
        if (input.Ids is null || input.Ids.Length == 0)
        {
            return LayuiResult.Error("请先勾选要移除的项");
        }

        var payload = new UpdateOrganizationUnitMembersInput
        {
            OrganizationUnitId = input.OrganizationUnitId,
            Ids = input.Ids
        };

        if (IsRoleMode(input.Mode))
        {
            await _organizationUnitAppService.RemoveRolesAsync(payload);
            return LayuiResult.Ok($"已移除 {input.Ids.Length} 个角色");
        }

        await _organizationUnitAppService.RemoveUsersAsync(payload);
        return LayuiResult.Ok($"已移除 {input.Ids.Length} 个成员");
    }

    /// <summary>上级机构树：新增与编辑共用，完整机构树（编辑时只是默认选中当前上级）。</summary>
    private async Task<List<OrganizationUnitOptionDto>> GetParentOptionsAsync()
    {
        var result = await _organizationUnitAppService.GetListAsync(new GetOrganizationUnitsInput
        {
            Sorting = "Code"
        });

        return BuildOptions(result.Items);
    }

    private static List<OrganizationUnitOptionDto> BuildOptions(IEnumerable<OrganizationUnitDto> units)
    {
        var options = new List<OrganizationUnitOptionDto>();

        foreach (var unit in units)
        {
            options.Add(new OrganizationUnitOptionDto
            {
                Id = unit.Id,
                DisplayName = unit.DisplayName,
                Children = BuildOptions(unit.Children)
            });
        }

        return options;
    }

    private async Task<List<PickerItemDto>> GetUserCandidatesAsync(Guid organizationUnitId, string? filter)
    {
        var result = await _organizationUnitAppService.GetUnaddedUsersAsync(new GetOrganizationUnitMembersInput
        {
            OrganizationUnitId = organizationUnitId,
            Filter = filter,
            MaxResultCount = 200
        });

        return result.Items.Select(user => new PickerItemDto
        {
            Id = user.Id,
            Title = user.UserName,
            SubTitle = BuildUserSubtitle(user),
            IsDisabled = !user.IsActive
        }).ToList();
    }

    private async Task<List<PickerItemDto>> GetRoleCandidatesAsync(Guid organizationUnitId, string? filter)
    {
        var result = await _organizationUnitAppService.GetUnaddedRolesAsync(new GetOrganizationUnitMembersInput
        {
            OrganizationUnitId = organizationUnitId,
            Filter = filter,
            MaxResultCount = 200
        });

        return result.Items.Select(role => new PickerItemDto
        {
            Id = role.Id,
            Title = role.Name,
            SubTitle = role.IsStatic ? "内置角色" : "自定义角色"
        }).ToList();
    }

    private static string? BuildUserSubtitle(OrganizationUnitMemberDto user)
    {
        var name = $"{user.Name} {user.Surname}".Trim();

        if (!string.IsNullOrWhiteSpace(name) && !string.IsNullOrWhiteSpace(user.Email))
        {
            return $"{name} · {user.Email}";
        }

        if (!string.IsNullOrWhiteSpace(name))
        {
            return name;
        }

        return string.IsNullOrWhiteSpace(user.Email) ? (user.IsActive ? "已激活" : "已停用") : user.Email;
    }

    private static bool IsRoleMode(string? mode) =>
        string.Equals(mode, OrganizationUnitPickerMode.Roles, StringComparison.OrdinalIgnoreCase);

    private static GetOrganizationUnitMembersInput ToMemberInput(OrganizationUnitMemberQueryInput input) => new()
    {
        OrganizationUnitId = input.OrganizationUnitId,
        Filter = input.Filter,
        SkipCount = (Math.Max(input.Page, 1) - 1) * input.Limit,
        MaxResultCount = input.Limit
    };

    /// <summary>转成 layui tree 需要的数据结构（id / title / children）</summary>
    private static List<object> ToTreeNodes(IEnumerable<OrganizationUnitDto> units, int depth)
    {
        return units.Select(unit => (object)new
        {
            id = unit.Id,
            title = unit.DisplayName,
            code = unit.Code,
            parentId = unit.ParentId,
            // 只展开第一层，避免机构很多时一进来就铺满屏幕
            spread = depth == 0,
            children = ToTreeNodes(unit.Children, depth + 1)
        }).ToList();
    }
}
