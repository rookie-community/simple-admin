using Admin.Security;
using Admin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Identity;
using Volo.Abp.Users;

namespace Admin.Web.Areas.Admin.Controllers;

/// <summary>
/// 用户管理。
/// GET 负责渲染列表页 / 提供表格数据 / 提供独立表单页，POST 一律为 AJAX 提交；
/// 表单页没有自己的按钮，弹层的「保存 / 取消」由列表页配置。
/// </summary>
[Area("Admin")]
[Authorize(IdentityPermissions.Users.Default)]
public class UsersController : AbpController
{
    private readonly IIdentityUserAppService _identityUserAppService;
    private readonly IIdentityRoleAppService _identityRoleAppService;
    private readonly IPermissionChecker _permissionChecker;
    private readonly ICurrentUser _currentUser;
    private readonly IAdminUserSecurityAppService _userSecurityAppService;

    public UsersController(
        IIdentityUserAppService identityUserAppService,
        IIdentityRoleAppService identityRoleAppService,
        IPermissionChecker permissionChecker,
        ICurrentUser currentUser,
        IAdminUserSecurityAppService userSecurityAppService)
    {
        _identityUserAppService = identityUserAppService;
        _identityRoleAppService = identityRoleAppService;
        _permissionChecker = permissionChecker;
        _currentUser = currentUser;
        _userSecurityAppService = userSecurityAppService;
    }

    public async Task<IActionResult> Index()
    {
        var model = new UserIndexViewModel
        {
            CanCreate = await _permissionChecker.IsGrantedAsync(IdentityPermissions.Users.Create),
            CanUpdate = await _permissionChecker.IsGrantedAsync(IdentityPermissions.Users.Update),
            CanDelete = await _permissionChecker.IsGrantedAsync(IdentityPermissions.Users.Delete),
            CanManagePermissions = await _permissionChecker.IsGrantedAsync(IdentityPermissions.Users.ManagePermissions),
        };

        return View(model);
    }

    /// <summary>分页查询用户列表（layui table 数据源）。</summary>
    [HttpGet]
    public async Task<LayuiResult> GetList(UserListQueryInput input)
    {
        var result = await _identityUserAppService.GetListAsync(new GetIdentityUsersInput
        {
            Filter = input.Filter,
            Sorting = BuildSorting(input.Field, input.Order),
            SkipCount = (Math.Max(input.Page, 1) - 1) * input.Limit,
            MaxResultCount = input.Limit
        });

        return LayuiResult.OkTable(result.TotalCount, result.Items);
    }

    /// <summary>新增用户表单页。</summary>
    [HttpGet]
    [Authorize(IdentityPermissions.Users.Create)]
    public async Task<IActionResult> Create()
    {
        var model = new UserFormDto { Roles = await GetRoleOptionsAsync(null) };

        return View(model);
    }

    /// <summary>编辑用户表单页。</summary>
    [HttpGet]
    [Authorize(IdentityPermissions.Users.Update)]
    public async Task<IActionResult> Edit(Guid id)
    {
        var user = await _identityUserAppService.GetAsync(id);
        var assigned = await GetAssignedRoleNamesAsync(id);

        var model = new UserFormDto
        {
            Id = user.Id,
            UserName = user.UserName ?? string.Empty,
            Name = user.Name,
            Surname = user.Surname,
            Email = user.Email,
            PhoneNumber = user.PhoneNumber,
            IsActive = user.IsActive,
            LockoutEnabled = user.LockoutEnabled,
            Roles = await GetRoleOptionsAsync(assigned)
        };

        return View(model);
    }

    /// <summary>用户详情（只读弹层）。</summary>
    [HttpGet]
    public async Task<IActionResult> Detail(Guid id)
    {
        var user = await _identityUserAppService.GetAsync(id);
        var security = await _userSecurityAppService.GetAsync(id);

        var model = new UserDetailDto
        {
            CanUpdate = await _permissionChecker.IsGrantedAsync(IdentityPermissions.Users.Update),
            Id = user.Id,
            UserName = user.UserName ?? string.Empty,
            Name = user.Name,
            Surname = user.Surname,
            Email = user.Email,
            EmailConfirmed = user.EmailConfirmed,
            PhoneNumber = user.PhoneNumber,
            PhoneNumberConfirmed = user.PhoneNumberConfirmed,
            IsActive = user.IsActive,
            LockoutEnabled = user.LockoutEnabled,
            AccessFailedCount = user.AccessFailedCount,
            LockoutEnd = user.LockoutEnd,
            LastPasswordChangeTime = user.LastPasswordChangeTime,
            CreationTime = user.CreationTime,
            LastModificationTime = user.LastModificationTime,
            RoleNames = (await GetAssignedRoleNamesAsync(id)).ToList(),
            Security = security
        };

        return View(model);
    }

    /// <summary>重置密码表单页。</summary>
    [HttpGet]
    [Authorize(IdentityPermissions.Users.Update)]
    public async Task<IActionResult> ResetPassword(Guid id)
    {
        var user = await _identityUserAppService.GetAsync(id);

        return View(new ResetPasswordFormDto
        {
            Id = user.Id,
            UserName = user.UserName ?? string.Empty
        });
    }

    /// <summary>新增用户。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(IdentityPermissions.Users.Create)]
    public async Task<LayuiResult> Create(UserSaveInput input)
    {
        if (string.IsNullOrWhiteSpace(input.Password))
        {
            return LayuiResult.Error("请填写初始密码");
        }

        await _identityUserAppService.CreateAsync(new IdentityUserCreateDto
        {
            UserName = input.UserName.Trim(),
            Password = input.Password,
            Name = input.Name,
            Surname = input.Surname,
            Email = Normalize(input.Email),
            PhoneNumber = Normalize(input.PhoneNumber),
            IsActive = input.IsActive,
            LockoutEnabled = input.LockoutEnabled,
            RoleNames = input.RoleNames ?? Array.Empty<string>()
        });

        return LayuiResult.Ok("新增用户成功");
    }

    /// <summary>更新用户。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(IdentityPermissions.Users.Update)]
    public async Task<LayuiResult> Update(UserSaveInput input)
    {
        if (!input.Id.HasValue)
        {
            return LayuiResult.Error("缺少用户 Id");
        }

        // 并发标记取自当前数据，避免 ABP 的并发令牌校验失败
        var current = await _identityUserAppService.GetAsync(input.Id.Value);

        await _identityUserAppService.UpdateAsync(input.Id.Value, new IdentityUserUpdateDto
        {
            UserName = input.UserName.Trim(),
            Password = string.IsNullOrWhiteSpace(input.Password) ? null : input.Password,
            Name = input.Name,
            Surname = input.Surname,
            Email = Normalize(input.Email),
            PhoneNumber = Normalize(input.PhoneNumber),
            IsActive = input.IsActive,
            LockoutEnabled = input.LockoutEnabled,
            RoleNames = input.RoleNames ?? Array.Empty<string>(),
            ConcurrencyStamp = current.ConcurrencyStamp
        });

        return LayuiResult.Ok("更新用户成功");
    }

    /// <summary>删除用户。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(IdentityPermissions.Users.Delete)]
    public async Task<LayuiResult> Delete(Guid id)
    {
        EnsureNotCurrentUser(new[] { id });

        return await DeleteUsersAsync(new[] { id });
    }

    /// <summary>批量删除用户。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(IdentityPermissions.Users.Delete)]
    public async Task<LayuiResult> BatchDelete(string ids)
    {
        var userIds = ParseIds(ids);

        if (userIds.Count == 0)
        {
            return LayuiResult.Error("未选择任何用户");
        }

        // 整批校验：勾选里含当前登录帐号就全部拒绝，避免把自己删掉导致会话失联
        EnsureNotCurrentUser(userIds);

        return await DeleteUsersAsync(userIds);
    }

    /// <summary>管理员重置密码：无需校验原密码。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(IdentityPermissions.Users.Update)]
    public async Task<LayuiResult> ResetPassword(ResetPasswordInput input)
    {
        if (!input.Id.HasValue)
        {
            return LayuiResult.Error("缺少用户 Id");
        }

        if (!string.Equals(input.NewPassword, input.ConfirmPassword, StringComparison.Ordinal))
        {
            return LayuiResult.Error("两次输入的新密码不一致");
        }

        var current = await _identityUserAppService.GetAsync(input.Id.Value);

        await _identityUserAppService.UpdateAsync(input.Id.Value, new IdentityUserUpdateDto
        {
            UserName = current.UserName ?? string.Empty,
            Password = input.NewPassword,
            Name = current.Name,
            Surname = current.Surname,
            Email = current.Email,
            PhoneNumber = current.PhoneNumber,
            IsActive = current.IsActive,
            LockoutEnabled = current.LockoutEnabled,
            RoleNames = (await GetAssignedRoleNamesAsync(input.Id.Value)).ToArray(),
            ConcurrencyStamp = current.ConcurrencyStamp
        });

        return LayuiResult.Ok("密码已重置");
    }

    // ===============================================================
    // 用户安全操作（解锁 / 重置两步验证 / 外部登录 / 声明 / 组织单元 / 会话）
    // ===============================================================

    /// <summary>解除登录锁定。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(IdentityPermissions.Users.Update)]
    public async Task<LayuiResult> Unlock(Guid userId)
    {
        try
        {
            await _userSecurityAppService.UnlockAsync(new AdminUserSecurityActionInput { UserId = userId });
            return LayuiResult.Ok("已解除锁定");
        }
        catch (UserFriendlyException ex)
        {
            return LayuiResult.Error(ex.Message);
        }
    }

    /// <summary>重置两步验证（关闭并作废认证器密钥与恢复码）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(IdentityPermissions.Users.Update)]
    public async Task<LayuiResult> ResetTwoFactor(Guid userId)
    {
        try
        {
            await _userSecurityAppService.ResetTwoFactorAsync(new AdminUserSecurityActionInput { UserId = userId });
            return LayuiResult.Ok("两步验证已重置");
        }
        catch (UserFriendlyException ex)
        {
            return LayuiResult.Error(ex.Message);
        }
    }

    /// <summary>解绑用户的外部登录。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(IdentityPermissions.Users.Update)]
    public async Task<LayuiResult> RemoveLogin(UserRemoveLoginInput input)
    {
        try
        {
            await _userSecurityAppService.RemoveLoginAsync(new AdminUserRemoveLoginInput
            {
                UserId = input.UserId,
                LoginProvider = input.LoginProvider,
                ProviderKey = input.ProviderKey
            });
            return LayuiResult.Ok("已解绑外部登录");
        }
        catch (UserFriendlyException ex)
        {
            return LayuiResult.Error(ex.Message);
        }
    }

    /// <summary>整体保存用户自定义声明。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(IdentityPermissions.Users.Update)]
    public async Task<LayuiResult> SaveClaims(UserSaveClaimsInput input)
    {
        try
        {
            List<AdminUserClaimDto> claims;
            try
            {
                claims = System.Text.Json.JsonSerializer.Deserialize<List<AdminUserClaimDto>>(
                             input.ClaimsJson ?? "[]",
                             new System.Text.Json.JsonSerializerOptions { PropertyNameCaseInsensitive = true })
                         ?? new List<AdminUserClaimDto>();
            }
            catch (System.Text.Json.JsonException)
            {
                return LayuiResult.Error("声明数据格式不正确");
            }

            await _userSecurityAppService.UpdateClaimsAsync(new AdminUserUpdateClaimsInput
            {
                UserId = input.UserId,
                Claims = claims
            });

            return LayuiResult.Ok("用户声明已保存");
        }
        catch (UserFriendlyException ex)
        {
            return LayuiResult.Error(ex.Message);
        }
    }

    /// <summary>整体保存用户所属组织单元。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(IdentityPermissions.Users.Update)]
    public async Task<LayuiResult> SaveOrganizationUnits(UserSaveOrganizationUnitsInput input)
    {
        try
        {
            var ids = (input.Ids ?? string.Empty)
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(x => Guid.TryParse(x, out var g) ? g : (Guid?)null)
                .Where(x => x.HasValue)
                .Select(x => x!.Value)
                .ToList();

            await _userSecurityAppService.UpdateOrganizationUnitsAsync(new AdminUserUpdateOrganizationUnitsInput
            {
                UserId = input.UserId,
                OrganizationUnitIds = ids
            });

            return LayuiResult.Ok("组织单元归属已保存");
        }
        catch (UserFriendlyException ex)
        {
            return LayuiResult.Error(ex.Message);
        }
    }

    /// <summary>注销用户某个会话。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(IdentityPermissions.Users.Update)]
    public async Task<LayuiResult> RevokeSession(UserSessionActionInput input)
    {
        try
        {
            await _userSecurityAppService.RevokeSessionAsync(new AdminUserSessionActionInput
            {
                UserId = input.UserId,
                SessionId = input.SessionId
            });
            return LayuiResult.Ok("会话已注销");
        }
        catch (UserFriendlyException ex)
        {
            return LayuiResult.Error(ex.Message);
        }
    }

    /// <summary>注销用户全部会话。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(IdentityPermissions.Users.Update)]
    public async Task<LayuiResult> RevokeAllSessions(Guid userId)
    {
        try
        {
            await _userSecurityAppService.RevokeAllSessionsAsync(new AdminUserSecurityActionInput { UserId = userId });
            return LayuiResult.Ok("该用户的全部会话已注销");
        }
        catch (UserFriendlyException ex)
        {
            return LayuiResult.Error(ex.Message);
        }
    }

    private async Task<LayuiResult> DeleteUsersAsync(IReadOnlyList<Guid> userIds)
    {
        foreach (var userId in userIds)
        {
            await _identityUserAppService.DeleteAsync(userId);
        }

        return LayuiResult.Ok(userIds.Count == 1 ? "删除用户成功" : $"已删除 {userIds.Count} 个用户");
    }

    /// <summary>当前登录帐号不允许被删除，否则会话会立即失联</summary>
    private void EnsureNotCurrentUser(IReadOnlyList<Guid> userIds)
    {
        if (_currentUser.Id is not null && userIds.Contains(_currentUser.Id.Value))
        {
            throw new UserFriendlyException("不能删除当前登录帐号");
        }
    }

    private async Task<List<RoleOptionDto>> GetRoleOptionsAsync(IReadOnlySet<string>? assignedNames)
    {
        var roles = await _identityRoleAppService.GetListAsync(new GetIdentityRolesInput { MaxResultCount = 1000 });

        return roles.Items
            .Select(role => new RoleOptionDto
            {
                Name = role.Name ?? string.Empty,
                IsAssigned = assignedNames?.Contains(role.Name ?? string.Empty) == true
            })
            .ToList();
    }

    private async Task<IReadOnlySet<string>> GetAssignedRoleNamesAsync(Guid userId)
    {
        var roles = await _identityUserAppService.GetRolesAsync(userId);

        return roles.Items
            .Select(x => x.Name ?? string.Empty)
            .Where(x => x.Length > 0)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static List<Guid> ParseIds(string? ids)
    {
        return (ids ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => Guid.TryParse(s, out var g) ? g : (Guid?)null)
            .Where(g => g.HasValue)
            .Select(g => g!.Value)
            .ToList();
    }

    private static readonly Dictionary<string, string> SortFields = new(StringComparer.OrdinalIgnoreCase)
    {
        ["userName"] = "UserName",
        ["name"] = "Name",
        ["email"] = "Email",
        ["phoneNumber"] = "PhoneNumber",
        ["isActive"] = "IsActive",
        ["creationTime"] = "CreationTime",
        ["lastModificationTime"] = "LastModificationTime",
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
