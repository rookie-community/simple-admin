using Admin.Security;

namespace Admin.Web.Models;

/// <summary>
/// 个人中心（自助线）视图模型。
/// 数据来源：社区版内建 IProfileAppService.GetAsync()（AbpAccountApplicationModule）。
/// 自助线不挂权限：仅允许操作 ICurrentUser.Id 对应的本人资料。
/// </summary>
public class MyProfileViewModel
{
    public string UserName { get; set; } = string.Empty;

    public string Email { get; set; } = string.Empty;

    public string? Name { get; set; }

    public string? Surname { get; set; }

    public string? PhoneNumber { get; set; }

    /// <summary>是否外部登录帐号（外部帐号无本地密码，隐藏改密卡片）。</summary>
    public bool IsExternal { get; set; }

    /// <summary>是否有本地密码（决定改密卡片显隐）。</summary>
    public bool HasPassword { get; set; }

    /// <summary>ABP 并发令牌，更新资料时回传。</summary>
    public string ConcurrencyStamp { get; set; } = string.Empty;
}

/// <summary>更新个人资料（自助线）。</summary>
public class UpdateProfileInput
{
    public string Email { get; set; } = string.Empty;

    public string? Name { get; set; }

    public string? Surname { get; set; }

    public string? PhoneNumber { get; set; }

    /// <summary>取自当前 ProfileDto，避免并发令牌校验失败。</summary>
    public string ConcurrencyStamp { get; set; } = string.Empty;
}

/// <summary>修改密码（自助线，需校验原密码）。命名避开框架 Volo.Abp.Account.ChangePasswordInput。</summary>
public class ChangePasswordFormInput
{
    public string CurrentPassword { get; set; } = string.Empty;

    public string NewPassword { get; set; } = string.Empty;

    public string ConfirmPassword { get; set; } = string.Empty;
}

/// <summary>两步验证页（自助线）。</summary>
public class TwoFactorViewModel
{
    /// <summary>是否已启用两步验证。</summary>
    public bool Enabled { get; set; }
}

/// <summary>启用两步验证时的密钥展示数据。</summary>
public class TwoFactorSetupDto
{
    /// <summary>Base32 密钥（手工输入用）。</summary>
    public string SharedKey { get; set; } = string.Empty;

    /// <summary>otpauth:// URI（认证器扫码/粘贴用；本后台未内置二维码库，认证器可手工添加）。</summary>
    public string OtpauthUri { get; set; } = string.Empty;
}

/// <summary>登录两步验证挑战页输入。</summary>
public class TwoFactorChallengeViewModel
{
    public bool ShowRecoveryInput { get; set; }
}

/// <summary>启用两步验证：提交认证器动态码。</summary>
public class EnableTwoFactorInput
{
    public string Code { get; set; } = string.Empty;
}

/// <summary>关闭两步验证：需原密码确认。</summary>
public class DisableTwoFactorInput
{
    public string Password { get; set; } = string.Empty;
}

/// <summary>用户委托页视图模型（A.7）。</summary>
public class DelegationsViewModel
{
    /// <summary>我委托出去的（我作为发起方，可删除）。</summary>
    public List<DelegationListDto> MyDelegations { get; set; } = new();

    /// <summary>委托给我的（只读；生效期间被委托人可用我的权限）。</summary>
    public List<DelegationListDto> DelegatedToMe { get; set; } = new();
}

/// <summary>账户关联页（含第三方登录绑定）。</summary>
public class LinkedAccountsViewModel
{
    public List<LinkedAccountViewModel> Accounts { get; set; } = new();

    /// <summary>当前帐号已绑定的外部登录。</summary>
    public List<AdminUserLoginDto> ExternalLogins { get; set; } = new();

    /// <summary>已启用的第三方登录提供程序。</summary>
    public List<ExternalProviderOption> Providers { get; set; } = new();

    public string? Message { get; set; }
}

/// <summary>解绑外部登录输入。</summary>
public class RemoveExternalLoginInput
{
    public string LoginProvider { get; set; } = string.Empty;

    public string ProviderKey { get; set; } = string.Empty;
}

/// <summary>个人中心 - 安全中心页视图模型。</summary>
public class MySecurityViewModel
{
    public MySecurityInfoDto Info { get; set; } = new();

    public List<MySessionDto> Sessions { get; set; } = new();

    public List<MySecurityLogDto> Logs { get; set; } = new();

    public long LogsTotalCount { get; set; }

    public MyPreferencesDto Preferences { get; set; } = new();

    /// <summary>当前 Web 会话绑定 Cookie 值（标识"当前会话"）。</summary>
    public string CurrentSessionId { get; set; } = string.Empty;
}
