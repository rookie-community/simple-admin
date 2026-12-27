using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Volo.Abp;
using Volo.Abp.Application.Services;
using Volo.Abp.Identity;

namespace Admin.Security;

/// <summary>
/// 用户安全管理（管理端）。ABP 社区版的 IIdentityUserAppService 不含解锁、重置两步验证、
/// 声明/外部登录/会话维护等方法（部分能力在 Pro），这里用 IdentityUserManager + 仓储补齐，
/// 供 Web 管理页与桌面端共用（桌面端经 /api/app/admin-user-security 调用）。
/// </summary>
[Authorize]
public class AdminUserSecurityAppService : ApplicationService, IAdminUserSecurityAppService
{
    private readonly IdentityUserManager _userManager;
    private readonly IIdentitySessionRepository _sessionRepository;
    private readonly IOrganizationUnitRepository _organizationUnitRepository;

    public AdminUserSecurityAppService(
        IdentityUserManager userManager,
        IIdentitySessionRepository sessionRepository,
        IOrganizationUnitRepository organizationUnitRepository)
    {
        _userManager = userManager;
        _sessionRepository = sessionRepository;
        _organizationUnitRepository = organizationUnitRepository;
    }

    [Authorize(IdentityPermissions.Users.Default)]
    public virtual async Task<AdminUserSecurityInfoDto> GetAsync(Guid userId)
    {
        var user = await _userManager.GetByIdAsync(userId);

        var logins = await _userManager.GetLoginsAsync(user);
        var claims = await _userManager.GetClaimsAsync(user);
        var sessions = await _sessionRepository.GetListAsync(sorting: "SignedIn DESC", userId: userId);
        var units = await _userManager.GetOrganizationUnitsAsync(user);
        var allUnits = await _organizationUnitRepository.GetListAsync(sorting: "Code");

        return new AdminUserSecurityInfoDto
        {
            UserId = user.Id,
            UserName = user.UserName ?? string.Empty,
            Email = user.Email,
            EmailConfirmed = user.EmailConfirmed,
            PhoneNumber = user.PhoneNumber,
            PhoneNumberConfirmed = user.PhoneNumberConfirmed,
            TwoFactorEnabled = await _userManager.GetTwoFactorEnabledAsync(user),
            LockoutEnabled = user.LockoutEnabled,
            IsLockedOut = user.LockoutEnd.HasValue && user.LockoutEnd.Value > DateTimeOffset.UtcNow,
            LockoutEnd = user.LockoutEnd,
            AccessFailedCount = user.AccessFailedCount,
            HasPassword = await _userManager.HasPasswordAsync(user),
            Logins = logins.Select(x => new AdminUserLoginDto
            {
                LoginProvider = x.LoginProvider,
                ProviderDisplayName = x.ProviderDisplayName ?? x.LoginProvider,
                ProviderKey = x.ProviderKey
            }).ToList(),
            Claims = claims.Select(x => new AdminUserClaimDto
            {
                Type = x.Type,
                Value = x.Value
            }).ToList(),
            Sessions = sessions.Select(x => new AdminUserSessionDto
            {
                SessionId = x.SessionId,
                Device = x.Device,
                DeviceInfo = x.DeviceInfo,
                ClientId = x.ClientId,
                IpAddresses = x.IpAddresses,
                SignedIn = x.SignedIn,
                LastAccessed = x.LastAccessed
            }).ToList(),
            OrganizationUnits = units.Select(x => new AdminOrganizationUnitRefDto
            {
                Id = x.Id,
                DisplayName = x.DisplayName,
                Code = x.Code
            }).ToList(),
            AllOrganizationUnits = allUnits.Select(x => new AdminOrganizationUnitRefDto
            {
                Id = x.Id,
                DisplayName = x.DisplayName,
                Code = x.Code
            }).ToList()
        };
    }

    /// <summary>解除登录锁定（清空锁定截止时间与连续失败次数）。</summary>
    [Authorize(IdentityPermissions.Users.Update)]
    public virtual async Task UnlockAsync(AdminUserSecurityActionInput input)
    {
        var user = await _userManager.GetByIdAsync(input.UserId);

        EnsureSucceeded(await _userManager.SetLockoutEndDateAsync(user, null));
        EnsureSucceeded(await _userManager.ResetAccessFailedCountAsync(user));
    }

    /// <summary>管理员重置两步验证（关闭两步验证并作废认证器密钥与恢复码）。</summary>
    [Authorize(IdentityPermissions.Users.Update)]
    public virtual async Task ResetTwoFactorAsync(AdminUserSecurityActionInput input)
    {
        var user = await _userManager.GetByIdAsync(input.UserId);

        EnsureSucceeded(await _userManager.SetTwoFactorEnabledAsync(user, false));
        EnsureSucceeded(await _userManager.ResetAuthenticatorKeyAsync(user));
        await _userManager.ResetRecoveryCodesAsync(user);
    }

    /// <summary>解绑用户的某个外部登录。</summary>
    [Authorize(IdentityPermissions.Users.Update)]
    public virtual async Task RemoveLoginAsync(AdminUserRemoveLoginInput input)
    {
        var user = await _userManager.GetByIdAsync(input.UserId);

        EnsureSucceeded(await _userManager.RemoveLoginAsync(user, input.LoginProvider, input.ProviderKey));
    }

    /// <summary>整体覆盖用户自定义声明（先移除旧声明再写入新声明）。</summary>
    [Authorize(IdentityPermissions.Users.Update)]
    public virtual async Task UpdateClaimsAsync(AdminUserUpdateClaimsInput input)
    {
        var user = await _userManager.GetByIdAsync(input.UserId);

        var existing = await _userManager.GetClaimsAsync(user);
        foreach (var claim in existing)
        {
            EnsureSucceeded(await _userManager.RemoveClaimAsync(user, claim));
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in input.Claims ?? new List<AdminUserClaimDto>())
        {
            var type = item.Type?.Trim();
            if (string.IsNullOrEmpty(type))
            {
                continue;
            }

            var key = type + "=" + (item.Value ?? string.Empty);
            if (!seen.Add(key))
            {
                continue;
            }

            EnsureSucceeded(await _userManager.AddClaimAsync(user, new Claim(type, item.Value ?? string.Empty)));
        }
    }

    /// <summary>整体设置用户所属组织单元。</summary>
    [Authorize(IdentityPermissions.Users.Update)]
    public virtual async Task UpdateOrganizationUnitsAsync(AdminUserUpdateOrganizationUnitsInput input)
    {
        var user = await _userManager.GetByIdAsync(input.UserId);

        var ids = (input.OrganizationUnitIds ?? new List<Guid>()).Distinct().ToArray();
        await _userManager.SetOrganizationUnitsAsync(user, ids);
    }

    /// <summary>强制注销指定用户的某个会话（Web 会话会因中间件校验失败在下次请求登出）。</summary>
    [Authorize(IdentityPermissions.Users.Update)]
    public virtual async Task RevokeSessionAsync(AdminUserSessionActionInput input)
    {
        var session = await _sessionRepository.FindAsync(input.SessionId);
        if (session == null || session.UserId != input.UserId)
        {
            throw new UserFriendlyException("会话不存在或已失效");
        }

        await _sessionRepository.DeleteAsync(session);
    }

    /// <summary>强制注销指定用户的全部会话。</summary>
    [Authorize(IdentityPermissions.Users.Update)]
    public virtual async Task RevokeAllSessionsAsync(AdminUserSecurityActionInput input)
    {
        await _sessionRepository.DeleteAllAsync(input.UserId);
    }

    private static void EnsureSucceeded(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new UserFriendlyException(string.Join("；", result.Errors.Select(e => e.Description).Distinct()));
        }
    }
}
