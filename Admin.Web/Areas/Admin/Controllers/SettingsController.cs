using System.Globalization;
using Admin.Localization;
using Admin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Options;
using Volo.Abp;
using Volo.Abp.Account.Settings;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Authorization;
using Volo.Abp.Emailing;
using Volo.Abp.Identity.Settings;
using Volo.Abp.Localization;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using Volo.Abp.Settings;
using Volo.Abp.Timing;
using Volo.Abp.Validation;

namespace Admin.Web.Areas.Admin.Controllers;

/// <summary>
/// 设置管理页（单页 Tab：邮件 / 本地化 / 通用 / 安全策略）。
///
/// 鉴权（设计 §1.1 结论 1，C-1 冻结）：复用既有权限常量，零新增权限定义——
///  - 页面与读写接口：<see cref="SettingManagementPermissions.Emailing"/>（ABP 10.6 事实上的"设置管理权"）；
///  - 发送测试邮件：<see cref="SettingManagementPermissions.EmailingTest"/>。
///
/// Provider 语义（Q5/D3）：注入 <see cref="ICurrentTenant"/> 随登录上下文自动判定——
/// 宿主 → 读写 G（global）；租户 → 读写 T + 当前租户 Id；租户读取为空时由 ABP fallback
/// 链自动回退宿主值（继承语义）。不做手动 Provider 切换器。
///
/// 安全（D4）：SmtpPassword 读永不返回（只回显 HasPassword）；写空 = 不修改。
/// 测试邮件（D5/Q2，禁止假成功）：先读配置 Email:IsEnabled（与 AdminDomainModule 同源），
/// false → 业务错误"邮件未启用"；true → 真实发送，SMTP 异常映射为可读错误。
/// </summary>
[Area("Admin")]
[Authorize(SettingManagementPermissions.Emailing)]
public class SettingsController : AbpController
{
    private readonly ISettingManager _settingManager;
    private readonly ISettingProvider _settingProvider;
    private readonly IOptions<IdentityOptions> _identityOptions;
    private readonly ICurrentTenant _currentTenant;
    private readonly IEmailSettingsAppService _emailSettingsAppService;
    private readonly IConfiguration _configuration;
    private readonly IStringLocalizer<AdminResource> _localizer;

    public SettingsController(
        ISettingManager settingManager,
        ISettingProvider settingProvider,
        IOptions<IdentityOptions> identityOptions,
        ICurrentTenant currentTenant,
        IEmailSettingsAppService emailSettingsAppService,
        IConfiguration configuration,
        IStringLocalizer<AdminResource> localizer)
    {
        _settingManager = settingManager;
        _settingProvider = settingProvider;
        _identityOptions = identityOptions;
        _currentTenant = currentTenant;
        _emailSettingsAppService = emailSettingsAppService;
        _configuration = configuration;
        _localizer = localizer;
    }

    /// <summary>设置管理页（服务端渲染初始值）。</summary>
    public async Task<IActionResult> Index()
    {
        var model = new SettingsIndexViewModel
        {
            Email = await BuildEmailViewModelAsync(),
            General = await BuildGeneralViewModelAsync(),
            Security = await BuildSecurityViewModelAsync()
        };

        return View(model);
    }

    /// <summary>读取邮件设置（AJAX 刷新用；密码永不回显）。</summary>
    [HttpGet]
    public async Task<LayuiResult> GetEmailSettings()
    {
        return LayuiResult.OkData(await BuildEmailViewModelAsync());
    }

    /// <summary>读取本地化/通用设置（AJAX 刷新用）。</summary>
    [HttpGet]
    public async Task<LayuiResult> GetGeneralSettings()
    {
        return LayuiResult.OkData(await BuildGeneralViewModelAsync());
    }

    /// <summary>读取安全策略（AJAX 刷新用）。</summary>
    [HttpGet]
    public async Task<LayuiResult> GetSecuritySettings()
    {
        return LayuiResult.OkData(await BuildSecurityViewModelAsync());
    }

    /// <summary>保存邮件设置（邮件 Tab）。密码留空 = 不修改。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<LayuiResult> SaveEmailSettings(EmailSettingSaveInput input)
    {
        // 必填校验（D3/Q5 口径：Host / Port / 发件地址）
        if (string.IsNullOrWhiteSpace(input.SmtpHost))
        {
            return LayuiResult.Error(_localizer["Settings:HostRequired"].Value);
        }

        var port = input.SmtpPort?.Trim();
        if (!int.TryParse(port, out var portNumber) || portNumber < 1 || portNumber > 65535)
        {
            return LayuiResult.Error(_localizer["Settings:PortInvalid"].Value);
        }

        if (string.IsNullOrWhiteSpace(input.DefaultFromAddress))
        {
            return LayuiResult.Error(_localizer["Settings:FromAddressRequired"].Value);
        }

        // 非密码字段：按输入保存（随上下文写 G 或 T）
        await WriteSettingAsync(EmailSettingNames.Smtp.Host, input.SmtpHost!.Trim());
        await WriteSettingAsync(EmailSettingNames.Smtp.Port, port);
        await WriteSettingAsync(EmailSettingNames.Smtp.UserName, input.SmtpUserName?.Trim() ?? string.Empty);
        await WriteSettingAsync(EmailSettingNames.Smtp.Domain, input.SmtpDomain?.Trim() ?? string.Empty);
        await WriteSettingAsync(EmailSettingNames.Smtp.EnableSsl, input.SmtpEnableSsl.ToString().ToLowerInvariant());
        await WriteSettingAsync(EmailSettingNames.Smtp.UseDefaultCredentials, input.SmtpUseDefaultCredentials.ToString().ToLowerInvariant());
        await WriteSettingAsync(EmailSettingNames.DefaultFromAddress, input.DefaultFromAddress!.Trim());
        await WriteSettingAsync(EmailSettingNames.DefaultFromDisplayName, input.DefaultFromDisplayName?.Trim() ?? string.Empty);

        // D4：密码为空 = 不修改；非空则写入（由设置体系按 IsEncrypted 加密落库）
        if (!string.IsNullOrEmpty(input.SmtpPassword))
        {
            await WriteSettingAsync(EmailSettingNames.Smtp.Password, input.SmtpPassword);
        }

        return LayuiResult.Ok(_localizer["Settings:Saved"].Value);
    }

    /// <summary>
    /// 保存安全策略（对齐 ABP Identity / Account 模块的内建设置名）。
    /// 所有字段全量写回：布尔值写 "true"/"false"，数值按不变文化写字符串。
    /// 保存后 <c>AbpIdentityOptionsManager</c> 会按当前 Provider 的最新值动态生成 IdentityOptions，
    /// 密码校验、锁定与登录约束立即生效。
    /// </summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<LayuiResult> SaveSecuritySettings(SecuritySettingSaveInput input)
    {
        if (input.PasswordRequiredLength is < 1 or > 128)
        {
            return LayuiResult.Error(_localizer["Settings:Security:RequiredLengthInvalid"].Value);
        }

        if (input.PasswordRequiredUniqueChars is < 1 or > 128)
        {
            return LayuiResult.Error(_localizer["Settings:Security:RequiredUniqueCharsInvalid"].Value);
        }

        if (input.LockoutDurationSeconds is < 1 or > 604800)
        {
            return LayuiResult.Error(_localizer["Settings:Security:LockoutDurationInvalid"].Value);
        }

        if (input.LockoutMaxFailedAccessAttempts is < 1 or > 100)
        {
            return LayuiResult.Error(_localizer["Settings:Security:MaxFailedAccessAttemptsInvalid"].Value);
        }

        // Identity 密码策略
        await WriteSettingAsync(
            IdentitySettingNames.Password.RequiredLength,
            input.PasswordRequiredLength.ToString(CultureInfo.InvariantCulture));
        await WriteSettingAsync(
            IdentitySettingNames.Password.RequiredUniqueChars,
            input.PasswordRequiredUniqueChars.ToString(CultureInfo.InvariantCulture));
        await WriteBoolSettingAsync(IdentitySettingNames.Password.RequireDigit, input.PasswordRequireDigit);
        await WriteBoolSettingAsync(IdentitySettingNames.Password.RequireLowercase, input.PasswordRequireLowercase);
        await WriteBoolSettingAsync(IdentitySettingNames.Password.RequireUppercase, input.PasswordRequireUppercase);
        await WriteBoolSettingAsync(IdentitySettingNames.Password.RequireNonAlphanumeric, input.PasswordRequireNonAlphanumeric);

        // Identity 锁定策略
        await WriteBoolSettingAsync(IdentitySettingNames.Lockout.AllowedForNewUsers, input.LockoutAllowedForNewUsers);
        await WriteSettingAsync(
            IdentitySettingNames.Lockout.LockoutDuration,
            input.LockoutDurationSeconds.ToString(CultureInfo.InvariantCulture));
        await WriteSettingAsync(
            IdentitySettingNames.Lockout.MaxFailedAccessAttempts,
            input.LockoutMaxFailedAccessAttempts.ToString(CultureInfo.InvariantCulture));

        // Identity 登录确认策略
        await WriteBoolSettingAsync(
            IdentitySettingNames.SignIn.RequireConfirmedEmail, input.SignInRequireConfirmedEmail);
        await WriteBoolSettingAsync(
            IdentitySettingNames.SignIn.RequireConfirmedPhoneNumber, input.SignInRequireConfirmedPhoneNumber);

        // Account 本地登录 / 自助注册开关（Web AccountController 读取并执行）
        await WriteBoolSettingAsync(AccountSettingNames.EnableLocalLogin, input.AccountEnableLocalLogin);
        await WriteBoolSettingAsync(
            AccountSettingNames.IsSelfRegistrationEnabled, input.AccountIsSelfRegistrationEnabled);

        // 刷新 ABP 动态 IdentityOptions 缓存：AbpIdentityOptionsManager 默认只构建一次，
        // 不刷新的话新密码策略要等进程重启才生效。
        await _identityOptions.SetAsync();

        return LayuiResult.Ok(_localizer["Settings:Saved"].Value);
    }

    /// <summary>保存本地化/通用设置（默认语言 + 时区；留空 = 不修改）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<LayuiResult> SaveGeneralSettings(GeneralSettingSaveInput input)
    {
        if (!string.IsNullOrWhiteSpace(input.DefaultLanguage))
        {
            await WriteSettingAsync(
                LocalizationSettingNames.DefaultLanguage,
                input.DefaultLanguage.Trim());
        }

        if (!string.IsNullOrWhiteSpace(input.TimeZone))
        {
            await WriteSettingAsync(TimingSettingNames.TimeZone, input.TimeZone.Trim());
        }

        return LayuiResult.Ok(_localizer["Settings:Saved"].Value);
    }

    /// <summary>发送测试邮件（D5/Q2 行为契约：禁止假成功）。</summary>
    [HttpPost]
    [Authorize(SettingManagementPermissions.EmailingTest)]
    [IgnoreAntiforgeryToken]
    public async Task<LayuiResult> SendTestEmail(TestEmailInput input)
    {
        if (string.IsNullOrWhiteSpace(input.TargetEmailAddress))
        {
            return LayuiResult.Error(_localizer["Settings:TestEmail:TargetRequired"].Value);
        }

        // 与 AdminDomainModule 同一配置来源判定（C-5/Q7：Email:IsEnabled 保持配置文件级）
        var isEmailEnabled = _configuration.GetValue<bool?>("Email:IsEnabled") ?? false;

        if (!isEmailEnabled)
        {
            // 明确"邮件未启用"业务提示——绝不委托 NullEmailSender 走"静默成功"分支
            return LayuiResult.Error(_localizer["Email:NotEnabled"].Value);
        }

        // 发件人取当前 Provider 语义下的 DefaultFromAddress；未配置时要求先配置（SendTestEmailInput 的
        // SenderEmailAddress 为必填，缺失会在发信时才失败，提前给出可读提示）
        var senderAddress = await ReadSettingAsync(EmailSettingNames.DefaultFromAddress);

        if (string.IsNullOrWhiteSpace(senderAddress))
        {
            return LayuiResult.Error(_localizer["Settings:TestEmail:SenderRequired"].Value);
        }

        try
        {
            await _emailSettingsAppService.SendTestEmailAsync(new SendTestEmailInput
            {
                SenderEmailAddress = senderAddress,
                TargetEmailAddress = input.TargetEmailAddress!.Trim(),
                Subject = input.Subject,
                Body = input.Body
            });
        }
        catch (Exception ex) when (ex is not AbpAuthorizationException and not AbpValidationException)
        {
            // SMTP 异常（SmtpException 等）映射为可读业务错误，由统一异常过滤器转 LayuiResult.Error
            throw new UserFriendlyException(
                string.Format(_localizer["Settings:TestEmail:Failed"].Value, ex.Message));
        }

        return LayuiResult.Ok(_localizer["Settings:TestEmail:Sent"].Value);
    }

    /* ------------------------------ Provider 语义（D3/Q5） ------------------------------ */

    /// <summary>是否宿主上下文（宿主 → G，租户 → T + 租户 Id）。</summary>
    private bool IsHostContext => _currentTenant.Id == null;

    /// <summary>
    /// 按当前上下文读设置：宿主读 G；租户读 T，为空时 ABP fallback 链自动回退宿主值（继承语义）。
    /// </summary>
    private Task<string?> ReadSettingAsync(string name)
    {
        return IsHostContext
            ? _settingManager.GetOrNullGlobalAsync(name)
            : _settingManager.GetOrNullForTenantAsync(name, _currentTenant.Id!.Value);
    }

    /// <summary>按当前上下文写设置：宿主写 G；租户写 T + 租户 Id。</summary>
    private Task WriteSettingAsync(string name, string? value)
    {
        return IsHostContext
            ? _settingManager.SetGlobalAsync(name, value)
            : _settingManager.SetForTenantAsync(_currentTenant.Id!.Value, name, value);
    }

    /// <summary>布尔设置统一按小写 "true"/"false" 落库（与 ABP 内建定义及邮件设置写法一致）。</summary>
    private Task WriteBoolSettingAsync(string name, bool value)
    {
        return WriteSettingAsync(name, value ? "true" : "false");
    }

    /// <summary>读生效值（当前上下文下 租户 → 宿主 → 定义默认值 的完整回退链）。</summary>
    private async Task<string?> ReadEffectiveSettingAsync(string name)
    {
        return await _settingProvider.GetOrNullAsync(name);
    }

    private async Task<int> ReadIntSettingAsync(string name, int defaultValue)
    {
        var raw = await ReadEffectiveSettingAsync(name);

        return int.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value
            : defaultValue;
    }

    private async Task<bool> ReadBoolSettingAsync(string name, bool defaultValue)
    {
        var raw = await ReadEffectiveSettingAsync(name);

        return bool.TryParse(raw, out var value) ? value : defaultValue;
    }

    private string BuildContextLabel()
    {
        return IsHostContext
            ? _localizer["Settings:Context:Host"].Value
            : string.Format(_localizer["Settings:Context:Tenant"].Value, _currentTenant.Name ?? string.Empty);
    }

    /* ------------------------------ 视图模型 ------------------------------ */

    private async Task<EmailSettingsViewModel> BuildEmailViewModelAsync()
    {
        return new EmailSettingsViewModel
        {
            SmtpHost = await ReadSettingAsync(EmailSettingNames.Smtp.Host) ?? string.Empty,
            SmtpPort = await ReadSettingAsync(EmailSettingNames.Smtp.Port) ?? string.Empty,
            SmtpUserName = await ReadSettingAsync(EmailSettingNames.Smtp.UserName) ?? string.Empty,
            HasPassword = !string.IsNullOrEmpty(await ReadSettingAsync(EmailSettingNames.Smtp.Password)),
            SmtpDomain = await ReadSettingAsync(EmailSettingNames.Smtp.Domain) ?? string.Empty,
            SmtpEnableSsl = string.Equals(
                await ReadSettingAsync(EmailSettingNames.Smtp.EnableSsl), "true", StringComparison.OrdinalIgnoreCase),
            SmtpUseDefaultCredentials = string.Equals(
                await ReadSettingAsync(EmailSettingNames.Smtp.UseDefaultCredentials), "true", StringComparison.OrdinalIgnoreCase),
            DefaultFromAddress = await ReadSettingAsync(EmailSettingNames.DefaultFromAddress) ?? string.Empty,
            DefaultFromDisplayName = await ReadSettingAsync(EmailSettingNames.DefaultFromDisplayName) ?? string.Empty,
            IsHostContext = IsHostContext,
            ContextLabel = BuildContextLabel(),
            EmailEnabled = _configuration.GetValue<bool?>("Email:IsEnabled") ?? false
        };
    }

    private async Task<GeneralSettingsViewModel> BuildGeneralViewModelAsync()
    {
        return new GeneralSettingsViewModel
        {
            DefaultLanguage = await ReadSettingAsync(LocalizationSettingNames.DefaultLanguage) ?? string.Empty,
            TimeZone = await ReadSettingAsync(TimingSettingNames.TimeZone) ?? string.Empty,
            IsHostContext = IsHostContext,
            ContextLabel = BuildContextLabel()
        };
    }

    /// <summary>
    /// 安全策略回显：读生效值（含定义默认值），因此未显式配置过的字段也能展示 ABP 的默认策略。
    /// 数值兜底与 ABP Identity 内建默认值保持一致，避免脏数据导致页面渲染失败。
    /// </summary>
    private async Task<SecuritySettingsViewModel> BuildSecurityViewModelAsync()
    {
        return new SecuritySettingsViewModel
        {
            PasswordRequiredLength = await ReadIntSettingAsync(IdentitySettingNames.Password.RequiredLength, 6),
            PasswordRequiredUniqueChars = await ReadIntSettingAsync(IdentitySettingNames.Password.RequiredUniqueChars, 1),
            PasswordRequireDigit = await ReadBoolSettingAsync(IdentitySettingNames.Password.RequireDigit, true),
            PasswordRequireLowercase = await ReadBoolSettingAsync(IdentitySettingNames.Password.RequireLowercase, true),
            PasswordRequireUppercase = await ReadBoolSettingAsync(IdentitySettingNames.Password.RequireUppercase, true),
            PasswordRequireNonAlphanumeric = await ReadBoolSettingAsync(IdentitySettingNames.Password.RequireNonAlphanumeric, true),
            LockoutAllowedForNewUsers = await ReadBoolSettingAsync(IdentitySettingNames.Lockout.AllowedForNewUsers, true),
            LockoutDurationSeconds = await ReadIntSettingAsync(IdentitySettingNames.Lockout.LockoutDuration, 300),
            LockoutMaxFailedAccessAttempts = await ReadIntSettingAsync(IdentitySettingNames.Lockout.MaxFailedAccessAttempts, 5),
            SignInRequireConfirmedEmail = await ReadBoolSettingAsync(IdentitySettingNames.SignIn.RequireConfirmedEmail, false),
            SignInRequireConfirmedPhoneNumber = await ReadBoolSettingAsync(IdentitySettingNames.SignIn.RequireConfirmedPhoneNumber, false),
            AccountEnableLocalLogin = await ReadBoolSettingAsync(AccountSettingNames.EnableLocalLogin, true),
            AccountIsSelfRegistrationEnabled = await ReadBoolSettingAsync(AccountSettingNames.IsSelfRegistrationEnabled, true)
        };
    }
}
