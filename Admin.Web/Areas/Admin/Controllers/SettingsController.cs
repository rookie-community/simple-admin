using Admin.Localization;
using Admin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Emailing;
using Volo.Abp.Localization;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using Volo.Abp.Settings;
using Volo.Abp.Timing;
using Volo.Abp.Validation;

namespace Admin.Web.Areas.Admin.Controllers;

/// <summary>
/// 设置管理页（单页 Tab：邮件 / 本地化 / 通用）。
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
public class SettingsController : AdminAreaController
{
    private readonly ISettingManager _settingManager;
    private readonly ICurrentTenant _currentTenant;
    private readonly IEmailSettingsAppService _emailSettingsAppService;
    private readonly IConfiguration _configuration;
    private readonly IStringLocalizer<AdminResource> _localizer;

    public SettingsController(
        ISettingManager settingManager,
        ICurrentTenant currentTenant,
        IEmailSettingsAppService emailSettingsAppService,
        IConfiguration configuration,
        IStringLocalizer<AdminResource> localizer,
        ILoggerFactory loggerFactory)
        : base(loggerFactory)
    {
        _settingManager = settingManager;
        _currentTenant = currentTenant;
        _emailSettingsAppService = emailSettingsAppService;
        _configuration = configuration;
        _localizer = localizer;
    }

    /// <summary>设置管理页（服务端渲染初始值）。</summary>
    public Task<IActionResult> Index()
    {
        return ExecuteViewAsync(async () =>
        {
            var model = new SettingsIndexViewModel
            {
                Email = await BuildEmailViewModelAsync(),
                General = await BuildGeneralViewModelAsync()
            };

            return View(model);
        });
    }

    /// <summary>读取邮件设置（AJAX 刷新用；密码永不回显）。</summary>
    [HttpGet]
    public Task<IActionResult> GetEmailSettings()
    {
        return ExecuteAsync(async () =>
            LayuiResult.OkData(await BuildEmailViewModelAsync()));
    }

    /// <summary>读取本地化/通用设置（AJAX 刷新用）。</summary>
    [HttpGet]
    public Task<IActionResult> GetGeneralSettings()
    {
        return ExecuteAsync(async () =>
            LayuiResult.OkData(await BuildGeneralViewModelAsync()));
    }

    /// <summary>保存邮件设置（邮件 Tab）。密码留空 = 不修改。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public Task<IActionResult> SaveEmailSettings(EmailSettingSaveInput input)
    {
        return ExecuteAsync(async () =>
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
        });
    }

    /// <summary>保存本地化/通用设置（默认语言 + 时区；留空 = 不修改）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public Task<IActionResult> SaveGeneralSettings(GeneralSettingSaveInput input)
    {
        return ExecuteAsync(async () =>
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
        });
    }

    /// <summary>发送测试邮件（D5/Q2 行为契约：禁止假成功）。</summary>
    [HttpPost]
    [Authorize(SettingManagementPermissions.EmailingTest)]
    [IgnoreAntiforgeryToken]
    public Task<IActionResult> SendTestEmail(TestEmailInput input)
    {
        return ExecuteAsync(async () =>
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
                // SMTP 异常（SmtpException 等）映射为可读业务错误，由 ExecuteAsync 统一转 LayuiResult.Error
                throw new UserFriendlyException(
                    string.Format(_localizer["Settings:TestEmail:Failed"].Value, ex.Message));
            }

            return LayuiResult.Ok(_localizer["Settings:TestEmail:Sent"].Value);
        });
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
}
