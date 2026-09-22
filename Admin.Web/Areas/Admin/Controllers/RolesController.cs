using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Admin.Web.Models;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Identity;

namespace Admin.Web.Areas.Admin.Controllers;

/// <summary>
/// 角色管理。
/// 内置（静态）角色不允许改名与删除，列表页也会隐藏对应按钮。
/// </summary>
[Area("Admin")]
[Authorize]
public class RolesController : AdminAreaController
{
    private readonly IIdentityRoleAppService _identityRoleAppService;
    private readonly IPermissionChecker _permissionChecker;

    public RolesController(
        IIdentityRoleAppService identityRoleAppService,
        IPermissionChecker permissionChecker,
        ILoggerFactory loggerFactory)
        : base(loggerFactory)
    {
        _identityRoleAppService = identityRoleAppService;
        _permissionChecker = permissionChecker;
    }

    public async Task<IActionResult> Index()
    {
        var model = new RoleIndexViewModel
        {
            CanCreate = await _permissionChecker.IsGrantedAsync(IdentityPermissions.Roles.Create),
            CanUpdate = await _permissionChecker.IsGrantedAsync(IdentityPermissions.Roles.Update),
            CanDelete = await _permissionChecker.IsGrantedAsync(IdentityPermissions.Roles.Delete),
            CanManagePermissions = await _permissionChecker.IsGrantedAsync(IdentityPermissions.Roles.ManagePermissions),
        };

        return View(model);
    }

    /// <summary>分页查询角色列表（layui table 数据源）。</summary>
    [HttpGet]
    public Task<IActionResult> GetList(RoleListQueryInput input)
    {
        return ExecuteAsync(async () =>
        {
            var result = await _identityRoleAppService.GetListAsync(new GetIdentityRolesInput
            {
                Filter = input.Filter,
                Sorting = BuildSorting(input.Field, input.Order),
                SkipCount = (Math.Max(input.Page, 1) - 1) * input.Limit,
                MaxResultCount = input.Limit
            });

            return LayuiResult.OkTable(result.TotalCount, result.Items);
        });
    }

    /// <summary>新增角色表单页。</summary>
    [HttpGet]
    public Task<IActionResult> Create()
    {
        return ExecuteViewAsync(() => Task.FromResult<IActionResult>(View("Form", new RoleFormDto())));
    }

    /// <summary>编辑角色表单页。</summary>
    [HttpGet]
    public Task<IActionResult> Edit(Guid id)
    {
        return ExecuteViewAsync(async () =>
        {
            var role = await _identityRoleAppService.GetAsync(id);

            var model = new RoleFormDto
            {
                Id = role.Id,
                Name = role.Name ?? string.Empty,
                IsDefault = role.IsDefault,
                IsPublic = role.IsPublic,
                IsStatic = role.IsStatic,
                ConcurrencyStamp = role.ConcurrencyStamp
            };

            return View("Form", model);
        });
    }

    /// <summary>角色详情（只读弹层）。</summary>
    [HttpGet]
    public Task<IActionResult> Detail(Guid id)
    {
        return ExecuteViewAsync(async () =>
        {
            var role = await _identityRoleAppService.GetAsync(id);

            var model = new RoleDetailDto
            {
                Id = role.Id,
                Name = role.Name ?? string.Empty,
                IsDefault = role.IsDefault,
                IsPublic = role.IsPublic,
                IsStatic = role.IsStatic,
                CreationTime = role.CreationTime,
                ConcurrencyStamp = role.ConcurrencyStamp
            };

            return View(model);
        });
    }

    /// <summary>新增角色。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public Task<IActionResult> Create(RoleSaveInput input)
    {
        return ExecuteAsync(async () =>
        {
            if (string.IsNullOrWhiteSpace(input.Name))
            {
                return LayuiResult.Error("请填写角色名称");
            }

            await _identityRoleAppService.CreateAsync(new IdentityRoleCreateDto
            {
                Name = input.Name.Trim(),
                IsDefault = input.IsDefault,
                IsPublic = input.IsPublic
            });

            return LayuiResult.Ok("新增角色成功");
        });
    }

    /// <summary>更新角色。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public Task<IActionResult> Update(RoleSaveInput input)
    {
        return ExecuteAsync(async () =>
        {
            if (!input.Id.HasValue)
            {
                return LayuiResult.Error("缺少角色 Id");
            }

            var current = await _identityRoleAppService.GetAsync(input.Id.Value);

            // 内置角色由系统维护，改名会影响代码里的角色名约定
            var name = current.IsStatic ? current.Name : input.Name?.Trim();

            if (string.IsNullOrWhiteSpace(name))
            {
                return LayuiResult.Error("请填写角色名称");
            }

            await _identityRoleAppService.UpdateAsync(input.Id.Value, new IdentityRoleUpdateDto
            {
                Name = name,
                IsDefault = input.IsDefault,
                IsPublic = input.IsPublic,
                ConcurrencyStamp = current.ConcurrencyStamp
            });

            return LayuiResult.Ok("更新角色成功");
        });
    }

    /// <summary>删除角色。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public Task<IActionResult> Delete(Guid id)
    {
        return ExecuteAsync(async () =>
        {
            var role = await _identityRoleAppService.GetAsync(id);

            if (role.IsStatic)
            {
                return LayuiResult.Error($"内置角色 {role.Name} 不允许删除");
            }

            await _identityRoleAppService.DeleteAsync(id);
            return LayuiResult.Ok("删除角色成功");
        });
    }

    /// <summary>批量删除角色；只要勾选里含内置角色就整批拒绝。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public Task<IActionResult> BatchDelete(string ids)
    {
        return ExecuteAsync(async () =>
        {
            var roleIds = (ids ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(s => Guid.TryParse(s, out var g) ? g : (Guid?)null)
                .Where(g => g.HasValue)
                .Select(g => g!.Value)
                .ToList();

            if (roleIds.Count == 0)
            {
                return LayuiResult.Error("未选择任何角色");
            }

            var staticNames = new List<string>();

            foreach (var roleId in roleIds)
            {
                var role = await _identityRoleAppService.GetAsync(roleId);

                if (role.IsStatic)
                {
                    staticNames.Add(role.Name ?? string.Empty);
                }
            }

            if (staticNames.Count > 0)
            {
                return LayuiResult.Error($"内置角色 {string.Join("、", staticNames)} 不允许删除");
            }

            foreach (var roleId in roleIds)
            {
                await _identityRoleAppService.DeleteAsync(roleId);
            }

            return LayuiResult.Ok($"已删除 {roleIds.Count} 个角色");
        });
    }

    private static readonly Dictionary<string, string> SortFields = new(StringComparer.OrdinalIgnoreCase)
    {
        ["name"] = "Name",
        ["isDefault"] = "IsDefault",
        ["isPublic"] = "IsPublic",
        ["isStatic"] = "IsStatic",
        ["creationTime"] = "CreationTime",
    };

    private static string? BuildSorting(string? field, string? order)
    {
        if (string.IsNullOrWhiteSpace(field) || !SortFields.TryGetValue(field, out var column))
        {
            return null;
        }

        var direction = string.Equals(order, "desc", StringComparison.OrdinalIgnoreCase) ? "desc" : "asc";
        return $"{column} {direction}";
    }
}
