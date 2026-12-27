using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Admin.Security;

// ======================================================================
// 管理端：用户安全信息（解锁 / 重置两步验证 / 外部登录 / 声明 / 组织单元 / 会话）
// ======================================================================

/// <summary>用户安全信息聚合（管理端用户详情页 / 桌面端安全窗口共用）。</summary>
public class AdminUserSecurityInfoDto
{
    public Guid UserId { get; set; }

    public string UserName { get; set; } = string.Empty;

    public string? Email { get; set; }

    public bool EmailConfirmed { get; set; }

    public string? PhoneNumber { get; set; }

    public bool PhoneNumberConfirmed { get; set; }

    public bool TwoFactorEnabled { get; set; }

    public bool LockoutEnabled { get; set; }

    /// <summary>当前是否处于锁定状态（LockoutEnd 晚于当前时间）。</summary>
    public bool IsLockedOut { get; set; }

    public DateTimeOffset? LockoutEnd { get; set; }

    public int AccessFailedCount { get; set; }

    public bool HasPassword { get; set; }

    public List<AdminUserLoginDto> Logins { get; set; } = new();

    public List<AdminUserClaimDto> Claims { get; set; } = new();

    public List<AdminUserSessionDto> Sessions { get; set; } = new();

    public List<AdminOrganizationUnitRefDto> OrganizationUnits { get; set; } = new();

    /// <summary>当前租户下全部组织单元（供勾选分配）。</summary>
    public List<AdminOrganizationUnitRefDto> AllOrganizationUnits { get; set; } = new();
}

public class AdminUserLoginDto
{
    public string LoginProvider { get; set; } = string.Empty;

    public string ProviderDisplayName { get; set; } = string.Empty;

    public string ProviderKey { get; set; } = string.Empty;
}

public class AdminUserClaimDto
{
    [Required]
    [StringLength(256)]
    public string Type { get; set; } = string.Empty;

    [StringLength(1024)]
    public string Value { get; set; } = string.Empty;
}

public class AdminUserSessionDto
{
    public string SessionId { get; set; } = string.Empty;

    public string Device { get; set; } = string.Empty;

    public string? DeviceInfo { get; set; }

    public string? ClientId { get; set; }

    public string? IpAddresses { get; set; }

    public DateTime SignedIn { get; set; }

    public DateTime? LastAccessed { get; set; }
}

public class AdminOrganizationUnitRefDto
{
    public Guid Id { get; set; }

    public string DisplayName { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;
}

public class AdminUserSecurityActionInput
{
    public Guid UserId { get; set; }
}

public class AdminUserRemoveLoginInput
{
    public Guid UserId { get; set; }

    [Required]
    [StringLength(128)]
    public string LoginProvider { get; set; } = string.Empty;

    [Required]
    [StringLength(256)]
    public string ProviderKey { get; set; } = string.Empty;
}

public class AdminUserUpdateClaimsInput
{
    public Guid UserId { get; set; }

    public List<AdminUserClaimDto> Claims { get; set; } = new();
}

public class AdminUserUpdateOrganizationUnitsInput
{
    public Guid UserId { get; set; }

    public List<Guid> OrganizationUnitIds { get; set; } = new();
}

public class AdminUserSessionActionInput
{
    public Guid UserId { get; set; }

    [Required]
    [StringLength(128)]
    public string SessionId { get; set; } = string.Empty;
}

public interface IAdminUserSecurityAppService : IApplicationService
{
    Task<AdminUserSecurityInfoDto> GetAsync(Guid userId);

    Task UnlockAsync(AdminUserSecurityActionInput input);

    Task ResetTwoFactorAsync(AdminUserSecurityActionInput input);

    Task RemoveLoginAsync(AdminUserRemoveLoginInput input);

    Task UpdateClaimsAsync(AdminUserUpdateClaimsInput input);

    Task UpdateOrganizationUnitsAsync(AdminUserUpdateOrganizationUnitsInput input);

    Task RevokeSessionAsync(AdminUserSessionActionInput input);

    Task RevokeAllSessionsAsync(AdminUserSecurityActionInput input);
}

// ======================================================================
// 自助端：我的安全中心（邮箱/手机确认、两步验证、我的会话、我的安全日志、偏好设置）
// ======================================================================

public class MySecurityInfoDto
{
    public Guid UserId { get; set; }

    public string UserName { get; set; } = string.Empty;

    public string? Email { get; set; }

    public bool EmailConfirmed { get; set; }

    public string? PhoneNumber { get; set; }

    public bool PhoneNumberConfirmed { get; set; }

    public bool TwoFactorEnabled { get; set; }

    public bool HasPassword { get; set; }

    /// <summary>是否绑定了至少一个外部登录方式。</summary>
    public bool IsExternal { get; set; }

    public List<AdminUserLoginDto> Logins { get; set; } = new();
}

public class MySessionDto
{
    public string SessionId { get; set; } = string.Empty;

    public string Device { get; set; } = string.Empty;

    public string? DeviceInfo { get; set; }

    public string? ClientId { get; set; }

    public string? IpAddresses { get; set; }

    public DateTime SignedIn { get; set; }

    public DateTime? LastAccessed { get; set; }

    /// <summary>是否为当前发起请求的会话（Web 端按会话绑定 Cookie 判定）。</summary>
    public bool IsCurrent { get; set; }
}

public class GetMySessionsInput
{
    /// <summary>当前会话绑定 Cookie 值（Web 端传入；桌面端可空）。</summary>
    [StringLength(128)]
    public string? CurrentSessionId { get; set; }
}

public class RevokeMySessionInput
{
    [Required]
    [StringLength(128)]
    public string SessionId { get; set; } = string.Empty;

    /// <summary>当前 Web 会话 Cookie（用于判断是否在注销自己当前的会话）。</summary>
    [StringLength(128)]
    public string? CurrentSessionId { get; set; }
}

public class RevokeOtherMySessionsInput
{
    [StringLength(128)]
    public string? CurrentSessionId { get; set; }
}

public class MySecurityLogDto : EntityDto<Guid>
{
    public string? Action { get; set; }

    public string? Identity { get; set; }

    public string? UserName { get; set; }

    public string? ClientIpAddress { get; set; }

    public string? ClientId { get; set; }

    public string? BrowserInfo { get; set; }

    public string? ApplicationName { get; set; }

    public DateTime CreationTime { get; set; }
}

public class GetMySecurityLogsInput : PagedAndSortedResultRequestDto
{
    public DateTime? StartTime { get; set; }

    public DateTime? EndTime { get; set; }
}

public class LanguageOptionDto
{
    public string Value { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;
}

/// <summary>当前用户的个人偏好（用户级设置，存 ABP 用户设置提供程序）。</summary>
public class MyPreferencesDto
{
    public string TimeZone { get; set; } = string.Empty;

    public string DefaultLanguage { get; set; } = string.Empty;

    /// <summary>可选时区（值 / 显示名）。</summary>
    public List<LanguageOptionDto> TimeZones { get; set; } = new();

    /// <summary>可选界面语言。</summary>
    public List<LanguageOptionDto> Languages { get; set; } = new();
}

public class SaveMyPreferencesInput
{
    [StringLength(64)]
    public string? TimeZone { get; set; }

    [StringLength(16)]
    public string? DefaultLanguage { get; set; }
}

public class SendEmailConfirmCodeByEmailInput
{
    [Required]
    [EmailAddress]
    [StringLength(256)]
    public string Email { get; set; } = string.Empty;
}

public class ConfirmEmailByEmailInput
{
    [Required]
    [EmailAddress]
    [StringLength(256)]
    public string Email { get; set; } = string.Empty;

    [Required]
    [StringLength(16)]
    public string Code { get; set; } = string.Empty;
}

public class ConfirmCodeInput
{
    [Required]
    [StringLength(16)]
    public string Code { get; set; } = string.Empty;
}

/// <summary>验证码已发送的结果（含脱敏后的接收目标，便于前端提示）。</summary>
public class ConfirmCodeSentDto
{
    public string Target { get; set; } = string.Empty;

    public int ExpiresInSeconds { get; set; }
}

public class TwoFactorSetupDto
{
    public string SharedKey { get; set; } = string.Empty;

    public string OtpauthUri { get; set; } = string.Empty;

    public bool Enabled { get; set; }
}

public class EnableTwoFactorInput
{
    [Required]
    [StringLength(16)]
    public string Code { get; set; } = string.Empty;
}

public class EnableTwoFactorResultDto
{
    public List<string> RecoveryCodes { get; set; } = new();
}

public class DisableTwoFactorInput
{
    /// <summary>当前密码（仅本地密码帐号必填，外部登录帐号可空）。</summary>
    [StringLength(128)]
    public string? Password { get; set; }
}

/// <summary>解绑当前登录用户自己的第三方登录（Web 与桌面端共用）。</summary>
public class RemoveMyExternalLoginInput
{
    [Required]
    [StringLength(128)]
    public string LoginProvider { get; set; } = string.Empty;

    [Required]
    [StringLength(256)]
    public string ProviderKey { get; set; } = string.Empty;
}

public interface IAdminProfileSecurityAppService : IApplicationService
{
    Task<MySecurityInfoDto> GetAsync();

    Task RemoveExternalLoginAsync(RemoveMyExternalLoginInput input);

    Task<ConfirmCodeSentDto> SendEmailConfirmCodeAsync();

    Task ConfirmEmailAsync(ConfirmCodeInput input);

    /// <summary>匿名按邮箱发送确认验证码（未验证邮箱无法登录时使用）。</summary>
    Task<ConfirmCodeSentDto> SendEmailConfirmCodeByEmailAsync(SendEmailConfirmCodeByEmailInput input);

    /// <summary>匿名按邮箱 + 验证码确认邮箱。</summary>
    Task ConfirmEmailByEmailAsync(ConfirmEmailByEmailInput input);

    Task<ConfirmCodeSentDto> SendPhoneConfirmCodeAsync();

    Task ConfirmPhoneAsync(ConfirmCodeInput input);

    Task<TwoFactorSetupDto> SetupTwoFactorAsync();

    Task<EnableTwoFactorResultDto> EnableTwoFactorAsync(EnableTwoFactorInput input);

    Task DisableTwoFactorAsync(DisableTwoFactorInput input);

    Task<List<MySessionDto>> GetSessionsAsync(GetMySessionsInput input);

    Task RevokeSessionAsync(RevokeMySessionInput input);

    Task RevokeOtherSessionsAsync(RevokeOtherMySessionsInput input);

    Task<PagedResultDto<MySecurityLogDto>> GetSecurityLogsAsync(GetMySecurityLogsInput input);

    Task<MyPreferencesDto> GetPreferencesAsync();

    Task SavePreferencesAsync(SaveMyPreferencesInput input);
}

/// <summary>邮箱确认验证码缓存项（缓存键：用户 Id）。</summary>
public class EmailConfirmationCodeCacheItem
{
    public string Token { get; set; } = string.Empty;

    public string Code { get; set; } = string.Empty;

    /// <summary>已输错次数（超过上限作废验证码，防暴力尝试）。</summary>
    public int Attempts { get; set; }
}

/// <summary>两步验证临时密钥缓存项（缓存键：用户 Id）。</summary>
public class TwoFactorSetupCacheItem
{
    public string Key { get; set; } = string.Empty;
}

/// <summary>
/// 短信发送抽象：当前项目未接入任何短信服务商，默认实现仅记录日志（开发/演示用）。
/// 生产环境请替换为真实实现（阿里云 / 腾讯云短信等）并移除日志中的验证码明文。
/// </summary>
public interface IAdminSmsSender
{
    Task SendAsync(string phoneNumber, string text);
}
