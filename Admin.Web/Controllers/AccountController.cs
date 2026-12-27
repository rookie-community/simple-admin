using Admin.Security;
using Admin.Web.Identity;
using Admin.Web.Models;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Volo.Abp;
using Volo.Abp.Account.Settings;
using Volo.Abp.Identity.Settings;
using Volo.Abp.AspNetCore.MultiTenancy;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Emailing;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.Identity.AspNetCore;
using Volo.Abp.MultiTenancy;
using Volo.Abp.Settings;
using IdentityUser = Volo.Abp.Identity.IdentityUser;
using SignInResult = Microsoft.AspNetCore.Identity.SignInResult;

namespace Admin.Web.Controllers;

/// 账户自助线：登录/注销 + 注册 + 忘记密码/重置密码（A.2）。
/// MVC 层直接调用 Identity 的 SignInManager / IdentityUserManager。
/// 登录/注销/注册会写入 Identity 安全日志，并在登录成功后清理动态声明缓存
/// （启用动态声明后，角色/权限变更依赖该缓存的失效才能立即生效）。
/// 登录/注册成功同时记录自管 Web 会话（A.5：社区版框架不写 AbpSessions，见 WebIdentitySessionService）。
/// 登录表单支持指定租户：登录成功后把租户写入 <c>__tenant</c> cookie，
/// 未指定时清除残留 cookie，保证会话始终落在正确的租户上下文。
[AllowAnonymous]
public class AccountController : AbpController
{
    private readonly SignInManager<IdentityUser> _signInManager;
    private readonly IdentityUserManager _userManager;
    private readonly IdentitySecurityLogManager _identitySecurityLogManager;
    private readonly IdentityDynamicClaimsPrincipalContributorCache _identityDynamicClaimsPrincipalContributorCache;
    private readonly ICurrentTenant _currentTenant;
    private readonly ITenantStore _tenantStore;
    private readonly IGuidGenerator _guidGenerator;
    private readonly IEmailSender _emailSender;
    private readonly WebIdentitySessionService _webSessionService;
    private readonly IConfiguration _configuration;
    private readonly ISettingProvider _settingProvider;
    private readonly IAdminProfileSecurityAppService _profileSecurityAppService;
    private readonly IOptions<ExternalProvidersOptions> _externalProvidersOptions;
    private readonly string _tenantCookieName;

    public AccountController(
        SignInManager<IdentityUser> signInManager,
        IdentityUserManager userManager,
        IdentitySecurityLogManager identitySecurityLogManager,
        IdentityDynamicClaimsPrincipalContributorCache identityDynamicClaimsPrincipalContributorCache,
        ICurrentTenant currentTenant,
        ITenantStore tenantStore,
        IGuidGenerator guidGenerator,
        IEmailSender emailSender,
        WebIdentitySessionService webSessionService,
        IConfiguration configuration,
        ISettingProvider settingProvider,
        IAdminProfileSecurityAppService profileSecurityAppService,
        IOptions<ExternalProvidersOptions> externalProvidersOptions,
        IOptions<AbpAspNetCoreMultiTenancyOptions> multiTenancyOptions)
    {
        _signInManager = signInManager;
        _userManager = userManager;
        _identitySecurityLogManager = identitySecurityLogManager;
        _identityDynamicClaimsPrincipalContributorCache = identityDynamicClaimsPrincipalContributorCache;
        _currentTenant = currentTenant;
        _tenantStore = tenantStore;
        _guidGenerator = guidGenerator;
        _emailSender = emailSender;
        _webSessionService = webSessionService;
        _configuration = configuration;
        _settingProvider = settingProvider;
        _profileSecurityAppService = profileSecurityAppService;
        _externalProvidersOptions = externalProvidersOptions;
        _tenantCookieName = multiTenancyOptions.Value.TenantKey;
    }

    [HttpGet]
    public async Task<IActionResult> Login(string? externalError = null)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return Redirect("~/");
        }

        // 回显当前上下文的租户名（由 __tenant cookie / 查询串解析而来），宿主侧留空
        return View(new LoginViewModel
        {
            Tenant = _currentTenant.Name,
            SelfRegistrationEnabled = await IsSettingEnabledAsync(AccountSettingNames.IsSelfRegistrationEnabled),
            ExternalProviders = GetEnabledExternalProviders(),
            ExternalError = externalError
        });
    }

    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Login(LoginViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return Json(new { success = false, message = "请输入用户名和密码" });
        }

        var tenantName = model.Tenant?.Trim();
        TenantConfiguration? tenant = null;

        if (!string.IsNullOrEmpty(tenantName))
        {
            // 先校验租户存在，再在租户上下文内完成登录，避免把用户名拿到宿主库里匹配
            tenant = await _tenantStore.FindAsync(tenantName);

            if (tenant == null)
            {
                return Json(new { success = false, message = $"租户 {tenantName} 不存在" });
            }
        }

        SignInResult result;

        using (_currentTenant.Change(tenant?.Id, tenant?.Name))
        {
            // ABP Account 内建开关：上下文（宿主 / 租户）禁用本地登录时直接拒绝
            if (!await IsSettingEnabledAsync(AccountSettingNames.EnableLocalLogin))
            {
                return Json(new { success = false, message = "当前租户已禁用本地账号登录" });
            }

            result = await _signInManager.PasswordSignInAsync(
                model.UserNameOrEmailAddress,
                model.Password,
                model.RememberMe,
                lockoutOnFailure: true);
        }

        // 无论成败都记录安全日志：与 Host 端 AccountController 行为保持一致。
        await _identitySecurityLogManager.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = IdentitySecurityLogIdentityConsts.Identity,
            Action = result.ToIdentitySecurityLogAction(),
            UserName = model.UserNameOrEmailAddress
        });

        if (result.Succeeded)
        {
            // 登录成功后清理动态声明缓存，确保拿到最新的角色/权限。
            using (_currentTenant.Change(tenant?.Id, tenant?.Name))
            {
                var user = await _userManager.FindByNameAsync(model.UserNameOrEmailAddress);
                if (user != null)
                {
                    await CompleteLoginAsync(user);
                }
            }

            // 把登录用的租户落成 cookie，后续请求由 CookieTenantResolver 解析；
            // 宿主登录则清除可能残留的旧租户 cookie。
            WriteTenantCookie(tenant, tenantName);

            return Json(new { success = true });
        }

        if (result.IsLockedOut)
        {
            return Json(new { success = false, message = "账户已被锁定，请稍后再试" });
        }

        if (result.RequiresTwoFactor)
        {
            // A.3：进入两步验证挑战页（前端按 twoFactor 标记跳转）
            return Json(new { success = false, twoFactor = true, message = "请输入两步验证动态码" });
        }

        if (result.IsNotAllowed)
        {
            // 开启了 RequireConfirmedEmail / RequireConfirmedPhoneNumber 但帐号尚未验证
            using (_currentTenant.Change(tenant?.Id, tenant?.Name))
            {
                var unverified = await _userManager.FindByNameAsync(model.UserNameOrEmailAddress)
                                 ?? await _userManager.FindByEmailAsync(model.UserNameOrEmailAddress);

                if (unverified != null && !unverified.EmailConfirmed)
                {
                    return Json(new
                    {
                        success = false,
                        needVerify = true,
                        email = unverified.Email,
                        message = "邮箱尚未验证，请先完成邮箱验证"
                    });
                }

                if (unverified != null && !unverified.PhoneNumberConfirmed)
                {
                    return Json(new
                    {
                        success = false,
                        needVerify = true,
                        email = unverified.Email,
                        message = "手机号尚未验证，请先完成手机号验证"
                    });
                }
            }

            return Json(new { success = false, message = "帐号尚未通过验证，暂不能登录" });
        }

        return Json(new { success = false, message = "用户名或密码错误" });
    }

    /// <summary>第三方登录：跳转到外部提供程序（Google / Microsoft / Facebook）。</summary>
    [HttpGet]
    public IActionResult ExternalLogin(string provider, string? returnUrl = null, string? mode = null)
    {
        var normalized = ExternalProvidersOptions.NormalizeName(provider);
        var enabled = GetEnabledExternalProviders();

        if (!enabled.Any(x => string.Equals(x.Name, normalized, StringComparison.OrdinalIgnoreCase)))
        {
            return RedirectToAction(nameof(Login), new { externalError = "未启用该第三方登录方式" });
        }

        var redirectUrl = Url.Action(nameof(ExternalLoginCallback), "Account", new { returnUrl, mode });
        var properties = _signInManager.ConfigureExternalAuthenticationProperties(normalized, redirectUrl);

        return Challenge(properties, normalized);
    }

    /// <summary>第三方登录回调：已绑定时直接登录；个人中心 mode=link 时绑定到当前帐号。</summary>
    [HttpGet]
    public async Task<IActionResult> ExternalLoginCallback(string? returnUrl = null, string? mode = null, string? remoteError = null)
    {
        if (!string.IsNullOrEmpty(remoteError))
        {
            return RedirectToAction(nameof(Login), new { externalError = "第三方登录失败：" + remoteError });
        }

        var info = await _signInManager.GetExternalLoginInfoAsync();
        if (info == null)
        {
            return RedirectToAction(nameof(Login), new { externalError = "第三方登录会话已超时，请重试" });
        }

        // 绑定模式：已登录用户在个人中心发起，把第三方帐号绑定到当前本地帐号
        if (string.Equals(mode, "link", StringComparison.OrdinalIgnoreCase))
        {
            var current = await _userManager.GetUserAsync(User);
            if (current == null)
            {
                return RedirectToAction(nameof(Login), new { externalError = "登录状态已失效，请重新登录后再绑定" });
            }

            var addResult = await _userManager.AddLoginAsync(current, info);
            var message = addResult.Succeeded
                ? $"已绑定第三方帐号：{info.ProviderDisplayName ?? info.LoginProvider}"
                : "绑定失败：" + string.Join("；", addResult.Errors.Select(e => e.Description));

            if (addResult.Succeeded)
            {
                await _identitySecurityLogManager.SaveAsync(new IdentitySecurityLogContext
                {
                    Identity = IdentitySecurityLogIdentityConsts.Identity,
                    Action = "LinkExternalLogin",
                    UserName = current.UserName
                });
            }

            var target = !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl)
                ? returnUrl
                : Url.Action("LinkedAccounts", "MyProfile", new { area = "Admin" })!;

            return Redirect(target + (target.Contains('?') ? "&" : "?") + "message=" + Uri.EscapeDataString(message));
        }

        var result = await _signInManager.ExternalLoginSignInAsync(
            info.LoginProvider, info.ProviderKey, isPersistent: false, bypassTwoFactor: false);

        if (result.Succeeded)
        {
            var user = await _userManager.FindByLoginAsync(info.LoginProvider, info.ProviderKey);

            if (user != null)
            {
                TenantConfiguration? tenant = null;
                if (user.TenantId.HasValue)
                {
                    tenant = await _tenantStore.FindAsync(user.TenantId.Value);
                }

                using (_currentTenant.Change(tenant?.Id, tenant?.Name))
                {
                    await CompleteLoginAsync(user);
                    await _identitySecurityLogManager.SaveAsync(new IdentitySecurityLogContext
                    {
                        Identity = IdentitySecurityLogIdentityConsts.Identity,
                        Action = "ExternalLogin",
                        UserName = user.UserName
                    });
                }

                WriteTenantCookie(tenant, tenant?.Name);

                if (!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl))
                {
                    return Redirect(returnUrl);
                }

                return Redirect("~/");
            }
        }

        if (result.RequiresTwoFactor)
        {
            return RedirectToAction(nameof(TwoFactor));
        }

        if (result.IsLockedOut)
        {
            return RedirectToAction(nameof(Login), new { externalError = "帐号已被锁定，请稍后再试" });
        }

        return RedirectToAction(nameof(Login), new
        {
            externalError = "该第三方帐号尚未绑定本地帐号，请先用本地帐号登录，再到「个人中心 - 账户关联」中绑定"
        });
    }

    /// <summary>邮箱验证页（未验证邮箱无法登录时进入，匿名可用）。</summary>
    [HttpGet]
    public IActionResult VerifyEmail(string? email = null)
    {
        return View(new VerifyEmailViewModel
        {
            Email = email ?? string.Empty,
            Tenant = _currentTenant.Name
        });
    }

    /// <summary>匿名发送邮箱验证码。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> SendVerifyEmailCode(string email, string? tenant = null)
    {
        if (string.IsNullOrWhiteSpace(email))
        {
            return Json(new { success = false, message = "请输入注册邮箱" });
        }

        try
        {
            TenantConfiguration? tenantConfig = null;
            if (!string.IsNullOrWhiteSpace(tenant))
            {
                tenantConfig = await _tenantStore.FindAsync(tenant.Trim());
                if (tenantConfig == null)
                {
                    return Json(new { success = false, message = $"租户 {tenant} 不存在" });
                }
            }

            ConfirmCodeSentDto sent;
            using (_currentTenant.Change(tenantConfig?.Id, tenantConfig?.Name))
            {
                sent = await _profileSecurityAppService.SendEmailConfirmCodeByEmailAsync(
                    new SendEmailConfirmCodeByEmailInput { Email = email.Trim() });
            }

            return Json(new { success = true, message = $"验证码已发送至 {sent.Target}，30 分钟内有效" });
        }
        catch (Exception ex) when (ex is UserFriendlyException or Volo.Abp.Validation.AbpValidationException)
        {
            return Json(new { success = false, message = ex.Message });
        }
    }

    /// <summary>匿名提交邮箱验证码完成验证。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> VerifyEmail(string email, string code, string? tenant = null)
    {
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(code))
        {
            return Json(new { success = false, message = "请输入邮箱和验证码" });
        }

        try
        {
            TenantConfiguration? tenantConfig = null;
            if (!string.IsNullOrWhiteSpace(tenant))
            {
                tenantConfig = await _tenantStore.FindAsync(tenant.Trim());
                if (tenantConfig == null)
                {
                    return Json(new { success = false, message = $"租户 {tenant} 不存在" });
                }
            }

            using (_currentTenant.Change(tenantConfig?.Id, tenantConfig?.Name))
            {
                await _profileSecurityAppService.ConfirmEmailByEmailAsync(
                    new ConfirmEmailByEmailInput { Email = email.Trim(), Code = code.Trim() });
            }

            return Json(new { success = true, message = "邮箱验证成功，请重新登录" });
        }
        catch (Exception ex) when (ex is UserFriendlyException or Volo.Abp.Validation.AbpValidationException)
        {
            return Json(new { success = false, message = ex.Message });
        }
    }

    [HttpGet]
    public async Task<IActionResult> Logout()
    {
        // A.5：注销时清理自管会话记录与绑定 Cookie
        var sessionId = Request.Cookies[WebIdentitySessionService.CookieName];

        if (!string.IsNullOrWhiteSpace(sessionId))
        {
            var session = await _webSessionService.FindByCookieValueAsync(sessionId);

            if (session != null)
            {
                await _webSessionService.DeleteAsync(session);
            }

            _webSessionService.RemoveCookie(HttpContext);
        }

        await _identitySecurityLogManager.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = IdentitySecurityLogIdentityConsts.Identity,
            Action = IdentitySecurityLogActionConsts.Logout
        });

        await _signInManager.SignOutAsync();
        return RedirectToAction("Login");
    }

    /// <summary>注册页（A.2 自助线）。租户语义与登录一致：留空注册到宿主。</summary>
    [HttpGet]
    public async Task<IActionResult> Register()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return Redirect("~/");
        }

        // ABP Account 内建开关：当前上下文关闭自助注册时直接回登录页
        if (!await IsSettingEnabledAsync(AccountSettingNames.IsSelfRegistrationEnabled))
        {
            return RedirectToAction("Login");
        }

        return View(new RegisterViewModel
        {
            Tenant = _currentTenant.Name
        });
    }

    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Register(RegisterViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return Json(new { success = false, message = "请完整填写注册信息" });
        }

        if (!string.Equals(model.Password, model.ConfirmPassword, StringComparison.Ordinal))
        {
            return Json(new { success = false, message = "两次输入的密码不一致" });
        }

        var tenantName = model.Tenant?.Trim();
        TenantConfiguration? tenant = null;

        if (!string.IsNullOrEmpty(tenantName))
        {
            tenant = await _tenantStore.FindAsync(tenantName);

            if (tenant == null)
            {
                return Json(new { success = false, message = $"租户 {tenantName} 不存在" });
            }
        }

        IdentityUser created;
        var needEmailVerify = false;

        using (_currentTenant.Change(tenant?.Id, tenant?.Name))
        {
            // ABP Account 内建开关：目标租户（或宿主）关闭自助注册时拒绝注册
            if (!await IsSettingEnabledAsync(AccountSettingNames.IsSelfRegistrationEnabled))
            {
                return Json(new { success = false, message = "当前租户未开放自助注册" });
            }

            var userName = model.UserName.Trim();
            var email = model.Email.Trim();

            if (await _userManager.FindByNameAsync(userName) != null)
            {
                return Json(new { success = false, message = "用户名已存在" });
            }

            if (await _userManager.FindByEmailAsync(email) != null)
            {
                return Json(new { success = false, message = "邮箱已被使用" });
            }

            created = new IdentityUser(_guidGenerator.Create(), userName, email, tenant?.Id);

            var createResult = await _userManager.CreateAsync(created, model.Password);

            if (!createResult.Succeeded)
            {
                var errors = string.Join("；", createResult.Errors.Select(e => e.Description).Distinct());
                return Json(new { success = false, message = errors });
            }

            // 与 ABP AccountAppService.RegisterAsync 对齐：新用户分配所有 IsDefault 角色
            await _userManager.AddDefaultRolesAsync(created);

            await _identitySecurityLogManager.SaveAsync(new IdentitySecurityLogContext
            {
                Identity = IdentitySecurityLogIdentityConsts.Identity,
                Action = "Register",
                UserName = userName
            });

            // 开启"登录必须验证邮箱"时：注册后自动发送邮箱验证码
            if (await IsSettingEnabledAsync(IdentitySettingNames.SignIn.RequireConfirmedEmail))
            {
                needEmailVerify = true;
                try
                {
                    await _profileSecurityAppService.SendEmailConfirmCodeByEmailAsync(
                        new SendEmailConfirmCodeByEmailInput { Email = created.Email! });
                }
                catch (UserFriendlyException)
                {
                    // 验证码发送失败（如邮件服务未启用）不阻断注册，用户可稍后在验证页重发
                }
            }

            // 注册即登录，并清理动态声明缓存（与登录行为一致）；
            // 需要邮箱验证时 SignInManager 会返回 NotAllowed，不建立登录态
            var registerSignIn = await _signInManager.PasswordSignInAsync(userName, model.Password, isPersistent: false, lockoutOnFailure: true);
            if (registerSignIn.Succeeded)
            {
                await CompleteLoginAsync(created);
            }
            else if (registerSignIn.IsNotAllowed)
            {
                needEmailVerify = true;
            }
        }

        // 与登录一致：把注册用的租户落成 cookie，后续请求由 CookieTenantResolver 解析
        WriteTenantCookie(tenant, tenantName);

        if (needEmailVerify)
        {
            return Json(new
            {
                success = true,
                needVerify = true,
                email = created.Email,
                message = "注册成功，请先完成邮箱验证"
            });
        }

        return Json(new { success = true });
    }

    /// <summary>忘记密码页：按邮箱发送重置链接（A.2 自助线）。</summary>
    [HttpGet]
    public IActionResult ForgotPassword()
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return Redirect("~/");
        }

        return View(new ForgotPasswordViewModel
        {
            Tenant = _currentTenant.Name
        });
    }

    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> ForgotPassword(ForgotPasswordViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return Json(new { success = false, message = "请填写正确的邮箱地址" });
        }

        var tenantName = model.Tenant?.Trim();
        TenantConfiguration? tenant = null;

        if (!string.IsNullOrEmpty(tenantName))
        {
            tenant = await _tenantStore.FindAsync(tenantName);

            if (tenant == null)
            {
                return Json(new { success = false, message = $"租户 {tenantName} 不存在" });
            }
        }

        IdentityUser? user;

        using (_currentTenant.Change(tenant?.Id, tenant?.Name))
        {
            user = await _userManager.FindByEmailAsync(model.Email.Trim());
        }

        // 防账号枚举：邮箱不存在也返回成功语义，仅不发送
        if (user == null)
        {
            return Json(new { success = true, message = "如果该邮箱已注册，重置链接将发送至邮箱，请查收" });
        }

        string resetLink;

        using (_currentTenant.Change(user.TenantId, tenant?.Name))
        {
            var token = await _userManager.GeneratePasswordResetTokenAsync(user);
            resetLink = Url.Action(
                "ResetPassword",
                "Account",
                new { userId = user.Id, token = Uri.EscapeDataString(token) },
                protocol: Request.Scheme)!;
        }

        // 与设置页测试邮件同一契约（禁止假成功）：Email:IsEnabled=false 时明确报"邮件未启用"
        var isEmailEnabled = _configuration.GetValue<bool?>("Email:IsEnabled") ?? false;

        if (!isEmailEnabled)
        {
            return Json(new { success = false, message = "邮件未启用：当前环境未开启邮件发送（Email:IsEnabled=false），请联系管理员在配置中启用，或由管理员在用户管理中重置密码" });
        }

        try
        {
            await _emailSender.SendAsync(
                user.Email!,
                "重置密码",
                $"您正在重置 {tenant?.Name ?? "宿主"} 后台的账户密码，请点击以下链接完成重置：<br/><br/><a href='{resetLink}'>{resetLink}</a><br/><br/>若非本人操作，请忽略本邮件。",
                isBodyHtml: true);
        }
        catch (Exception ex)
        {
            // SMTP 配置错误等异常必须如实反馈（不假成功）
            return Json(new { success = false, message = $"邮件发送失败：{ex.Message}" });
        }

        return Json(new { success = true, message = "重置链接已发送，请查收邮件" });
    }

    /// <summary>重置密码落地页（邮件链接进入）。</summary>
    [HttpGet]
    public async Task<IActionResult> ResetPassword(Guid userId, string? token)
    {
        if (User.Identity?.IsAuthenticated == true)
        {
            return Redirect("~/");
        }

        if (userId == Guid.Empty || string.IsNullOrWhiteSpace(token))
        {
            return RedirectToAction("Login");
        }

        var user = await _userManager.FindByIdAsync(userId.ToString());

        if (user == null)
        {
            return RedirectToAction("Login");
        }

        return View(new ResetPasswordViewModel
        {
            UserId = userId,
            Token = token,
            UserName = user.UserName
        });
    }

    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> ResetPassword(ResetPasswordViewModel model)
    {
        if (!ModelState.IsValid)
        {
            return Json(new { success = false, message = "请完整填写重置信息" });
        }

        if (!string.Equals(model.NewPassword, model.ConfirmPassword, StringComparison.Ordinal))
        {
            return Json(new { success = false, message = "两次输入的新密码不一致" });
        }

        var user = await _userManager.FindByIdAsync(model.UserId.ToString());

        if (user == null)
        {
            return Json(new { success = false, message = "用户不存在" });
        }

        var result = await _userManager.ResetPasswordAsync(user, model.Token, model.NewPassword);

        if (!result.Succeeded)
        {
            var errors = string.Join("；", result.Errors.Select(e => e.Description).Distinct());
            return Json(new { success = false, message = $"重置失败：{errors}" });
        }

        await _identitySecurityLogManager.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = IdentitySecurityLogIdentityConsts.Identity,
            Action = "ResetPassword",
            UserName = user.UserName
        });

        return Json(new { success = true, message = "密码已重置，请使用新密码登录" });
    }

    /// <summary>登录两步验证挑战页（A.3）：密码验证返回 RequiresTwoFactor 后进入。</summary>
    [HttpGet]
    public async Task<IActionResult> TwoFactor()
    {
        var user = await _signInManager.GetTwoFactorAuthenticationUserAsync();

        if (user == null)
        {
            return RedirectToAction("Login");
        }

        return View(new TwoFactorChallengeViewModel());
    }

    /// <summary>两步验证：认证器动态码登录。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> TwoFactorCode(VerifyTwoFactorCodeInput input)
    {
        if (!ModelState.IsValid)
        {
            return Json(new { success = false, message = "请输入动态码" });
        }

        var user = await _signInManager.GetTwoFactorAuthenticationUserAsync();

        if (user == null)
        {
            return Json(new { success = false, message = "两步验证会话已超时，请重新登录" });
        }

        var result = await _signInManager.TwoFactorSignInAsync(
            TokenOptions.DefaultAuthenticatorProvider,
            input.Code.Trim(),
            isPersistent: false,
            rememberClient: input.RememberClient);

        await _identitySecurityLogManager.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = IdentitySecurityLogIdentityConsts.Identity,
            Action = result.Succeeded ? "Login" : "InvalidTwoFactorCode",
            UserName = user.UserName
        });

        if (result.Succeeded)
        {
            await CompleteLoginAsync(user);
            return Json(new { success = true });
        }

        if (result.IsLockedOut)
        {
            return Json(new { success = false, message = "账户已被锁定，请稍后再试" });
        }

        return Json(new { success = false, message = "动态码不正确" });
    }

    /// <summary>两步验证：一次性恢复码登录（成功后该码作废）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> TwoFactorRecoveryCode(VerifyRecoveryCodeInput input)
    {
        if (!ModelState.IsValid)
        {
            return Json(new { success = false, message = "请输入恢复码" });
        }

        var user = await _signInManager.GetTwoFactorAuthenticationUserAsync();

        if (user == null)
        {
            return Json(new { success = false, message = "两步验证会话已超时，请重新登录" });
        }

        var result = await _signInManager.TwoFactorRecoveryCodeSignInAsync(input.Code.Trim());

        await _identitySecurityLogManager.SaveAsync(new IdentitySecurityLogContext
        {
            Identity = IdentitySecurityLogIdentityConsts.Identity,
            Action = result.Succeeded ? "Login" : "InvalidRecoveryCode",
            UserName = user.UserName
        });

        if (result.Succeeded)
        {
            await CompleteLoginAsync(user);
            return Json(new { success = true });
        }

        if (result.IsLockedOut)
        {
            return Json(new { success = false, message = "账户已被锁定，请稍后再试" });
        }

        return Json(new { success = false, message = "恢复码不正确或已使用" });
    }

    /// <summary>登录成功后的公共收尾：清理动态声明缓存 + 记录自管 Web 会话（A.5）。</summary>
    private async Task CompleteLoginAsync(IdentityUser user)
    {
        await _identityDynamicClaimsPrincipalContributorCache.ClearAsync(user.Id, user.TenantId);
        await _webSessionService.CreateAsync(user, HttpContext);
    }

    /// <summary>把租户写入 <c>__tenant</c> cookie（与登录成功后的行为一致）；宿主则清除残留。</summary>
    private void WriteTenantCookie(TenantConfiguration? tenant, string? tenantName)
    {
        if (tenant != null)
        {
            Response.Cookies.Append(
                _tenantCookieName,
                tenant.Name ?? tenantName!,
                new CookieOptions
                {
                    Path = "/",
                    HttpOnly = true,
                    Secure = Request.IsHttps,
                    SameSite = SameSiteMode.Lax
                });
        }
        else
        {
            Response.Cookies.Delete(_tenantCookieName, new CookieOptions { Path = "/" });
        }
    }

    /// <summary>
    /// 读取 ABP Account 模块的布尔设置（Abp.Account.EnableLocalLogin / IsSelfRegistrationEnabled）。
    /// 通过 ISettingProvider 走完整回退链（当前租户 → 宿主 → 定义默认值）；
    /// 未配置或值非法时按 ABP 默认值（true）处理。
    /// </summary>
    private async Task<bool> IsSettingEnabledAsync(string name)
    {
        var value = await _settingProvider.GetOrNullAsync(name);

        return !bool.TryParse(value, out var enabled) || enabled;
    }

    /// <summary>读取并规范化已启用的第三方登录方式（去重）。</summary>
    private List<ExternalProviderOption> GetEnabledExternalProviders()
    {
        return _externalProvidersOptions.Value.GetEnabledProviders()
            .Select(x =>
            {
                var name = ExternalProvidersOptions.NormalizeName(x.Name);
                return new ExternalProviderOption
                {
                    Name = name,
                    DisplayName = string.IsNullOrWhiteSpace(x.DisplayName) ? name : x.DisplayName
                };
            })
            .GroupBy(x => x.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .ToList();
    }
}
