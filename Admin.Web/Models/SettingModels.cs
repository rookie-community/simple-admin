namespace Admin.Web.Models;

/// <summary>
/// 设置管理页视图模型（页面初始渲染用）。
/// Provider 语义（Q5）：随登录上下文自动判定——宿主 → 读写 G；租户 → 读写 T + 租户 Id，
/// 无手动 Provider 切换器，页首常驻上下文标识。
/// </summary>
public class SettingsIndexViewModel
{
    public EmailSettingsViewModel Email { get; set; } = new();

    public GeneralSettingsViewModel General { get; set; } = new();

    /// <summary>ABP Identity / Account 内建安全策略设置（密码、锁定、登录与注册）。</summary>
    public SecuritySettingsViewModel Security { get; set; } = new();
}

/// <summary>
/// 安全策略回显模型：映射 ABP Identity 的 Password / Lockout / SignIn 设置与 Account 的
/// IsSelfRegistrationEnabled / EnableLocalLogin 设置。未显式设置时展示 ABP 定义中的默认值；
/// 写回后由 <c>AbpIdentityOptionsManager</c> 在运行时动态读取，立即对密码校验与登录生效。
/// </summary>
public class SecuritySettingsViewModel
{
    public int PasswordRequiredLength { get; set; }

    public int PasswordRequiredUniqueChars { get; set; }

    public bool PasswordRequireDigit { get; set; }

    public bool PasswordRequireLowercase { get; set; }

    public bool PasswordRequireUppercase { get; set; }

    public bool PasswordRequireNonAlphanumeric { get; set; }

    public bool LockoutAllowedForNewUsers { get; set; }

    /// <summary>锁定时长（秒），对应 Abp.Identity.Lockout.LockoutDuration。</summary>
    public int LockoutDurationSeconds { get; set; }

    public int LockoutMaxFailedAccessAttempts { get; set; }

    public bool SignInRequireConfirmedEmail { get; set; }

    public bool SignInRequireConfirmedPhoneNumber { get; set; }

    public bool AccountEnableLocalLogin { get; set; }

    public bool AccountIsSelfRegistrationEnabled { get; set; }
}

/// <summary>安全策略保存输入（与回显模型字段一一对应）。</summary>
public class SecuritySettingSaveInput
{
    public int PasswordRequiredLength { get; set; }

    public int PasswordRequiredUniqueChars { get; set; }

    public bool PasswordRequireDigit { get; set; }

    public bool PasswordRequireLowercase { get; set; }

    public bool PasswordRequireUppercase { get; set; }

    public bool PasswordRequireNonAlphanumeric { get; set; }

    public bool LockoutAllowedForNewUsers { get; set; }

    public int LockoutDurationSeconds { get; set; }

    public int LockoutMaxFailedAccessAttempts { get; set; }

    public bool SignInRequireConfirmedEmail { get; set; }

    public bool SignInRequireConfirmedPhoneNumber { get; set; }

    public bool AccountEnableLocalLogin { get; set; }

    public bool AccountIsSelfRegistrationEnabled { get; set; }
}

/// <summary>
/// 邮件设置回显模型。字段对齐 Desktop EmailSettingView（9 项），但
/// SmtpPassword <b>永不回显</b>（明文/密文都不出现在任何 GET 响应），只回显 <see cref="HasPassword"/>。
/// </summary>
public class EmailSettingsViewModel
{
    public string SmtpHost { get; set; } = string.Empty;

    public string SmtpPort { get; set; } = string.Empty;

    public string SmtpUserName { get; set; } = string.Empty;

    /// <summary>是否已设置过密码（回显布尔，不回显值）。</summary>
    public bool HasPassword { get; set; }

    public string SmtpDomain { get; set; } = string.Empty;

    public bool SmtpEnableSsl { get; set; }

    public bool SmtpUseDefaultCredentials { get; set; }

    public string DefaultFromAddress { get; set; } = string.Empty;

    public string DefaultFromDisplayName { get; set; } = string.Empty;

    /// <summary>是否宿主上下文（宿主 → G，租户 → T）。</summary>
    public bool IsHostContext { get; set; }

    /// <summary>页首常驻上下文标识文案（已本地化）。</summary>
    public string ContextLabel { get; set; } = string.Empty;

    /// <summary>当前环境邮件是否启用（Email:IsEnabled，配置文件级，Q7 本期不搬设置页）。</summary>
    public bool EmailEnabled { get; set; }
}

/// <summary>本地化 + 通用 Tab 的回显模型（P1 最小化：默认语言 + 时区 + 占位，U6）。</summary>
public class GeneralSettingsViewModel
{
    public string DefaultLanguage { get; set; } = string.Empty;

    public string TimeZone { get; set; } = string.Empty;

    public bool IsHostContext { get; set; }

    public string ContextLabel { get; set; } = string.Empty;
}

/// <summary>邮件设置保存输入（邮件 Tab 保存）。SmtpPassword 留空 = 不修改（编辑语义）。</summary>
public class EmailSettingSaveInput
{
    public string? SmtpHost { get; set; }

    public string? SmtpPort { get; set; }

    public string? SmtpUserName { get; set; }

    public string? SmtpPassword { get; set; }

    public string? SmtpDomain { get; set; }

    public bool SmtpEnableSsl { get; set; }

    public bool SmtpUseDefaultCredentials { get; set; }

    public string? DefaultFromAddress { get; set; }

    public string? DefaultFromDisplayName { get; set; }
}

/// <summary>本地化/通用设置保存输入。</summary>
public class GeneralSettingSaveInput
{
    /// <summary>默认语言（如 zh-Hans / zh-Hant / en）；留空 = 不修改。</summary>
    public string? DefaultLanguage { get; set; }

    /// <summary>时区（IANA 名称，如 Asia/Shanghai）；留空 = 不修改。</summary>
    public string? TimeZone { get; set; }
}

/// <summary>发送测试邮件输入（对齐 Desktop SendTestEmailView：收件人必填，主题/正文可选）。</summary>
public class TestEmailInput
{
    public string? TargetEmailAddress { get; set; }

    public string? Subject { get; set; }

    public string? Body { get; set; }
}
