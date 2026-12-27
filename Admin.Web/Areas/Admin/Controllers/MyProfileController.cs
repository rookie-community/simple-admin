using Admin.Security;
using Admin.Web.Identity;
using Admin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Volo.Abp;
using Volo.Abp.Account;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Identity;
using Volo.Abp.Users;
using AccountChangePasswordInput = Volo.Abp.Account.ChangePasswordInput;
using IdentityUser = Volo.Abp.Identity.IdentityUser;
using SecDisableTwoFactorInput = Admin.Security.DisableTwoFactorInput;
using SecEnableTwoFactorInput = Admin.Security.EnableTwoFactorInput;
using SecTwoFactorSetupDto = Admin.Security.TwoFactorSetupDto;

namespace Admin.Web.Areas.Admin.Controllers;

/// <summary>
/// 个人中心（自助线）。
/// 复用社区版内建 IProfileAppService（AbpAccountApplicationModule）读写本人资料与改密；
/// 改密前额外校验原密码（框架 ProfileAppService.ChangePasswordAsync 不校验原密码，
/// 自研后台必须补上这一层）。
/// 安全中心（邮箱/手机确认、两步验证、我的会话、我的安全日志、个人偏好、第三方登录绑定）
/// 统一走 Admin.Application 的 IAdminProfileSecurityAppService，与桌面端共用同一套逻辑。
/// 自助线不挂权限：仅允许操作 ICurrentUser 对应的本人资料。
/// </summary>
[Area("Admin")]
[Authorize]
public class MyProfileController : AbpController
{
    private readonly IProfileAppService _profileAppService;
    private readonly IdentityUserManager _userManager;
    private readonly ICurrentUser _currentUser;
    private readonly IdentityLinkUserManager _linkUserManager;
    private readonly IdentityUserDelegationManager _delegationManager;
    private readonly SignInManager<IdentityUser> _signInManager;
    private readonly IAdminProfileSecurityAppService _profileSecurityAppService;
    private readonly IOptions<ExternalProvidersOptions> _externalProvidersOptions;

    public MyProfileController(
        IProfileAppService profileAppService,
        IdentityUserManager userManager,
        ICurrentUser currentUser,
        IdentityLinkUserManager linkUserManager,
        IdentityUserDelegationManager delegationManager,
        SignInManager<IdentityUser> signInManager,
        IAdminProfileSecurityAppService profileSecurityAppService,
        IOptions<ExternalProvidersOptions> externalProvidersOptions)
    {
        _profileAppService = profileAppService;
        _userManager = userManager;
        _currentUser = currentUser;
        _linkUserManager = linkUserManager;
        _delegationManager = delegationManager;
        _signInManager = signInManager;
        _profileSecurityAppService = profileSecurityAppService;
        _externalProvidersOptions = externalProvidersOptions;
    }

    /// <summary>个人中心页（整页，嵌在外壳 iframe 内）。</summary>
    public async Task<IActionResult> Index()
    {
        if (_currentUser.Id == null)
        {
            throw new UserFriendlyException("未获取到当前登录用户");
        }

        var profile = await _profileAppService.GetAsync();

        return View(new MyProfileViewModel
        {
            UserName = profile.UserName ?? string.Empty,
            Email = profile.Email ?? string.Empty,
            Name = profile.Name,
            Surname = profile.Surname,
            PhoneNumber = profile.PhoneNumber,
            IsExternal = profile.IsExternal,
            HasPassword = profile.HasPassword,
            ConcurrencyStamp = profile.ConcurrencyStamp ?? string.Empty
        });
    }

    /// <summary>更新个人资料（Email/姓名/手机号；并发令牌取自当前数据）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<LayuiResult> UpdateProfile(UpdateProfileInput input)
    {
        if (_currentUser.Id == null)
        {
            return LayuiResult.Error("未获取到当前登录用户");
        }

        if (string.IsNullOrWhiteSpace(input.Email))
        {
            return LayuiResult.Error("请填写邮箱地址");
        }

        // 不改用户名（UserName=null 语义为"保持不变"），并发令牌回传避免校验失败
        await _profileAppService.UpdateAsync(new UpdateProfileDto
        {
            UserName = null,
            Email = input.Email.Trim(),
            Name = input.Name?.Trim(),
            Surname = input.Surname?.Trim(),
            PhoneNumber = input.PhoneNumber?.Trim(),
            ConcurrencyStamp = input.ConcurrencyStamp
        });

        return LayuiResult.Ok("个人资料已更新");
    }

    /// <summary>修改密码（校验原密码 + 两次一致性；成功后其他会话将随 SecurityStamp 校验失效）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<LayuiResult> ChangePassword(ChangePasswordFormInput input)
    {
        if (_currentUser.Id == null)
        {
            return LayuiResult.Error("未获取到当前登录用户");
        }

        if (string.IsNullOrWhiteSpace(input.CurrentPassword))
        {
            return LayuiResult.Error("请输入当前密码");
        }

        if (string.IsNullOrWhiteSpace(input.NewPassword))
        {
            return LayuiResult.Error("请输入新密码");
        }

        if (!string.Equals(input.NewPassword, input.ConfirmPassword, StringComparison.Ordinal))
        {
            return LayuiResult.Error("两次输入的新密码不一致");
        }

        if (string.Equals(input.NewPassword, input.CurrentPassword, StringComparison.Ordinal))
        {
            return LayuiResult.Error("新密码不能与当前密码相同");
        }

        // 框架 ChangePasswordAsync 不校验原密码，这里显式补验（锁定计数不累计）
        var user = await _userManager.GetByIdAsync(_currentUser.Id.Value);
        var passwordOk = await _userManager.CheckPasswordAsync(user, input.CurrentPassword);

        if (!passwordOk)
        {
            return LayuiResult.Error("当前密码不正确");
        }

        await _profileAppService.ChangePasswordAsync(new AccountChangePasswordInput
        {
            CurrentPassword = input.CurrentPassword,
            NewPassword = input.NewPassword
        });

        return LayuiResult.Ok("密码已修改，其他登录会话将陆续失效");
    }

    // ===============================================================
    // 安全中心（邮箱/手机确认、会话、安全日志、偏好设置）
    // ===============================================================

    /// <summary>安全中心页（弹层整页）。</summary>
    public async Task<IActionResult> Security()
    {
        var currentSessionId = Request.Cookies[WebIdentitySessionService.CookieName] ?? string.Empty;

        var model = new MySecurityViewModel
        {
            Info = await _profileSecurityAppService.GetAsync(),
            Sessions = await _profileSecurityAppService.GetSessionsAsync(
                new GetMySessionsInput { CurrentSessionId = currentSessionId }),
            Preferences = await _profileSecurityAppService.GetPreferencesAsync(),
            CurrentSessionId = currentSessionId
        };

        var logs = await _profileSecurityAppService.GetSecurityLogsAsync(new GetMySecurityLogsInput
        {
            MaxResultCount = 20,
            SkipCount = 0
        });
        model.Logs = logs.Items.ToList();
        model.LogsTotalCount = logs.TotalCount;

        return View(model);
    }

    /// <summary>发送邮箱确认验证码。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<LayuiResult> SendEmailConfirmCode()
    {
        try
        {
            var sent = await _profileSecurityAppService.SendEmailConfirmCodeAsync();
            return LayuiResult.Ok($"验证码已发送至 {sent.Target}，{(sent.ExpiresInSeconds / 60)} 分钟内有效");
        }
        catch (UserFriendlyException ex)
        {
            return LayuiResult.Error(ex.Message);
        }
    }

    /// <summary>提交邮箱确认验证码。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<LayuiResult> ConfirmEmailCode(ConfirmCodeInput input)
    {
        try
        {
            await _profileSecurityAppService.ConfirmEmailAsync(input);
            return LayuiResult.Ok("邮箱验证成功");
        }
        catch (UserFriendlyException ex)
        {
            return LayuiResult.Error(ex.Message);
        }
    }

    /// <summary>发送手机确认验证码。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<LayuiResult> SendPhoneConfirmCode()
    {
        try
        {
            var sent = await _profileSecurityAppService.SendPhoneConfirmCodeAsync();
            return LayuiResult.Ok($"验证码已发送至 {sent.Target}，{sent.ExpiresInSeconds} 秒内有效");
        }
        catch (UserFriendlyException ex)
        {
            return LayuiResult.Error(ex.Message);
        }
    }

    /// <summary>提交手机确认验证码。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<LayuiResult> ConfirmPhoneCode(ConfirmCodeInput input)
    {
        try
        {
            await _profileSecurityAppService.ConfirmPhoneAsync(input);

            // 手机确认可能刷新安全戳，刷新当前 Cookie 票据避免被登出
            var user = await CurrentUserOrThrowAsync();
            await _signInManager.RefreshSignInAsync(user);

            return LayuiResult.Ok("手机号验证成功");
        }
        catch (UserFriendlyException ex)
        {
            return LayuiResult.Error(ex.Message);
        }
    }

    /// <summary>注销本人指定会话（注销当前会话后下次请求会被登出）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<LayuiResult> RevokeSession(RevokeMySessionInput input)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(input.SessionId))
            {
                return LayuiResult.Error("缺少会话标识");
            }

            await _profileSecurityAppService.RevokeSessionAsync(input);

            return LayuiResult.Ok("会话已注销");
        }
        catch (UserFriendlyException ex)
        {
            return LayuiResult.Error(ex.Message);
        }
    }

    /// <summary>注销除当前会话外的其他全部会话。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<LayuiResult> RevokeOtherSessions()
    {
        try
        {
            var currentSessionId = Request.Cookies[WebIdentitySessionService.CookieName];
            await _profileSecurityAppService.RevokeOtherSessionsAsync(
                new RevokeOtherMySessionsInput { CurrentSessionId = currentSessionId });

            return LayuiResult.Ok("其他会话已全部注销");
        }
        catch (UserFriendlyException ex)
        {
            return LayuiResult.Error(ex.Message);
        }
    }

    /// <summary>保存个人偏好（用户级时区 / 界面语言）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<LayuiResult> SavePreferences(SaveMyPreferencesInput input)
    {
        try
        {
            await _profileSecurityAppService.SavePreferencesAsync(input);

            // Web 端同时把界面语言落到 Culture Cookie，立即生效
            var language = input.DefaultLanguage?.Trim();
            if (!string.IsNullOrEmpty(language) && IsRegisteredCulture(language))
            {
                Response.Cookies.Append(
                    CookieRequestCultureProvider.DefaultCookieName,
                    CookieRequestCultureProvider.MakeCookieValue(new RequestCulture(language, language)),
                    new CookieOptions { Path = "/", Expires = DateTimeOffset.UtcNow.AddYears(1) });
            }

            return LayuiResult.Ok("偏好设置已保存");
        }
        catch (UserFriendlyException ex)
        {
            return LayuiResult.Error(ex.Message);
        }
    }

    // ===============================================================
    // 两步验证（逻辑在 IAdminProfileSecurityAppService，Web/Desktop 共用）
    // ===============================================================

    /// <summary>两步验证页（A.3，自助线）。</summary>
    public async Task<IActionResult> TwoFactor()
    {
        var info = await _profileSecurityAppService.GetAsync();

        return View(new TwoFactorViewModel
        {
            Enabled = info.TwoFactorEnabled
        });
    }

    /// <summary>获取认证器密钥（首次设置会落库生成；已存在则回显当前密钥）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<LayuiResult> SetupTwoFactorKey()
    {
        try
        {
            var dto = await _profileSecurityAppService.SetupTwoFactorAsync();

            // 首次生成密钥会更新安全戳，刷新当前登录票据避免被登出
            var user = await CurrentUserOrThrowAsync();
            await _signInManager.RefreshSignInAsync(user);

            return LayuiResult.OkData(new SecTwoFactorSetupDto
            {
                SharedKey = dto.SharedKey,
                OtpauthUri = dto.OtpauthUri
            });
        }
        catch (UserFriendlyException ex)
        {
            return LayuiResult.Error(ex.Message);
        }
    }

    /// <summary>验证动态码并启用两步验证；成功返回一次性恢复码。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<LayuiResult> EnableTwoFactor(global::Admin.Web.Models.EnableTwoFactorInput input)
    {
        try
        {
            var result = await _profileSecurityAppService.EnableTwoFactorAsync(
                new SecEnableTwoFactorInput { Code = input.Code });

            return LayuiResult.OkData(new { recoveryCodes = result.RecoveryCodes });
        }
        catch (UserFriendlyException ex)
        {
            return LayuiResult.Error(ex.Message);
        }
    }

    /// <summary>关闭两步验证（需原密码；关闭并作废恢复码）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<LayuiResult> DisableTwoFactor(global::Admin.Web.Models.DisableTwoFactorInput input)
    {
        try
        {
            await _profileSecurityAppService.DisableTwoFactorAsync(
                new SecDisableTwoFactorInput { Password = input.Password });

            // 关闭后重置了认证器密钥（安全戳变更），刷新当前登录票据
            var user = await CurrentUserOrThrowAsync();
            await _signInManager.RefreshSignInAsync(user);

            return LayuiResult.Ok("两步验证已关闭");
        }
        catch (UserFriendlyException ex)
        {
            return LayuiResult.Error(ex.Message);
        }
    }

    // ===============================================================
    // 账户关联（含第三方登录绑定）
    // ===============================================================

    /// <summary>账户关联页（A.7 + 第三方登录绑定）：本地关联账户 + 已绑定的外部登录。</summary>
    public async Task<IActionResult> LinkedAccounts(string? message = null)
    {
        var me = CurrentUserInfoOrThrow();
        var links = await _linkUserManager.GetListAsync(new IdentityLinkUserInfo(me.Id, me.TenantId));

        var rows = new List<LinkedAccountViewModel>();

        foreach (var link in links)
        {
            var (otherId, otherTenantId, isSource) = link.SourceUserId == me.Id
                ? (link.TargetUserId, link.TargetTenantId, true)
                : (link.SourceUserId, link.SourceTenantId, false);

            var other = await _userManager.FindSharedUserByIdAsync(otherId.ToString());

            rows.Add(new LinkedAccountViewModel
            {
                UserId = otherId,
                UserName = other?.UserName ?? otherId.ToString(),
                TenantId = otherTenantId,
                IsSource = isSource
            });
        }

        var security = await _profileSecurityAppService.GetAsync();

        return View(new LinkedAccountsViewModel
        {
            Accounts = rows,
            ExternalLogins = security.Logins,
            Providers = GetEnabledExternalProviders(),
            Message = message
        });
    }

    /// <summary>解绑当前帐号的某个外部登录（至少保留一种登录方式）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<LayuiResult> RemoveExternalLogin(RemoveExternalLoginInput input)
    {
        if (string.IsNullOrWhiteSpace(input.LoginProvider) || string.IsNullOrWhiteSpace(input.ProviderKey))
        {
            return LayuiResult.Error("缺少外部登录标识");
        }

        try
        {
            // 规则（至少保留一种登录方式）统一收敛在应用服务，Web 与桌面端共用
            await _profileSecurityAppService.RemoveExternalLoginAsync(new RemoveMyExternalLoginInput
            {
                LoginProvider = input.LoginProvider,
                ProviderKey = input.ProviderKey
            });
            return LayuiResult.Ok("已解绑第三方帐号");
        }
        catch (UserFriendlyException ex)
        {
            return LayuiResult.Error(ex.Message);
        }
    }

    /// <summary>解除关联（对方 UserId；关联为双向对称，任一方都可解除）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<LayuiResult> Unlink(UnlinkInput input)
    {
        var me = CurrentUserInfoOrThrow();
        var other = await _userManager.FindSharedUserByIdAsync(input.TargetUserId.ToString());

        if (other == null)
        {
            return LayuiResult.Error("对方账户不存在或已被删除");
        }

        await _linkUserManager.UnlinkAsync(
            new IdentityLinkUserInfo(me.Id, me.TenantId),
            new IdentityLinkUserInfo(other.Id, other.TenantId));

        return LayuiResult.Ok("已解除关联");
    }

    // ===============================================================
    // 用户委托（A.7）
    // ===============================================================

    /// <summary>用户委托页（A.7）：我委托出去的 + 委托给我的。</summary>
    public async Task<IActionResult> Delegations()
    {
        var me = CurrentUserInfoOrThrow();
        var now = DateTime.UtcNow;

        var mine = await _delegationManager.GetListAsync(sourceUserId: me.Id);
        var forMe = await _delegationManager.GetListAsync(targetUserId: me.Id);

        var rows = new List<DelegationListDto>();
        foreach (var d in mine)
        {
            rows.Add(new DelegationListDto
            {
                Id = d.Id,
                TargetUserId = d.TargetUserId,
                TargetUserName = (await _userManager.FindSharedUserByIdAsync(d.TargetUserId.ToString()))?.UserName ?? d.TargetUserId.ToString(),
                StartTime = d.StartTime,
                EndTime = d.EndTime,
                IsActive = d.StartTime <= now && now <= d.EndTime
            });
        }

        var forMeNames = new Dictionary<Guid, string>();
        foreach (var d in forMe)
        {
            var source = await _userManager.FindSharedUserByIdAsync(d.SourceUserId.ToString());
            forMeNames[d.SourceUserId] = source?.UserName ?? d.SourceUserId.ToString();
        }

        return View(new DelegationsViewModel
        {
            MyDelegations = rows,
            DelegatedToMe = forMe
                .Select(d => new { d.Id, d.StartTime, d.EndTime, Name = forMeNames.GetValueOrDefault(d.SourceUserId, "—") })
                .Select(x => new DelegationListDto
                {
                    Id = x.Id,
                    TargetUserId = Guid.Empty,
                    TargetUserName = x.Name,
                    StartTime = x.StartTime,
                    EndTime = x.EndTime,
                    IsActive = x.StartTime <= now && now <= x.EndTime
                })
                .ToList()
        });
    }

    /// <summary>新建委托：把我的权限在指定时间段委托给目标用户。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<LayuiResult> CreateDelegation(CreateDelegationInput input)
    {
        var me = CurrentUserInfoOrThrow();

        var userName = input.TargetUserName?.Trim();

        if (string.IsNullOrEmpty(userName))
        {
            return LayuiResult.Error("请填写被委托用户名");
        }

        if (!DateTime.TryParse(input.StartTime, out var start) ||
            !DateTime.TryParse(input.EndTime, out var end))
        {
            return LayuiResult.Error("请填写正确的起止时间");
        }

        if (start >= end)
        {
            return LayuiResult.Error("开始时间必须早于结束时间");
        }

        var target = await _userManager.FindSharedUserByNameAsync(userName);

        if (target == null)
        {
            return LayuiResult.Error($"用户 {userName} 不存在");
        }

        await _delegationManager.DelegateNewUserAsync(me.Id, target.Id, start.ToUniversalTime(), end.ToUniversalTime());

        return LayuiResult.Ok("委托已创建");
    }

    /// <summary>删除我的委托（只能删除自己作为发起方的）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public async Task<LayuiResult> DeleteDelegation(DeleteDelegationInput input)
    {
        var me = CurrentUserInfoOrThrow();
        await _delegationManager.DeleteDelegationAsync(input.Id, me.Id);

        return LayuiResult.Ok("委托已删除");
    }

    // ===============================================================
    // 内部助手
    // ===============================================================

    private async Task<IdentityUser> CurrentUserOrThrowAsync()
    {
        if (_currentUser.Id == null)
        {
            throw new UserFriendlyException("未获取到当前登录用户");
        }

        return await _userManager.GetByIdAsync(_currentUser.Id.Value);
    }

    private (Guid Id, Guid? TenantId) CurrentUserInfoOrThrow()
    {
        if (_currentUser.Id == null)
        {
            throw new UserFriendlyException("未获取到当前登录用户");
        }

        return (_currentUser.Id.Value, _currentUser.TenantId);
    }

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

    private static bool IsRegisteredCulture(string culture)
    {
        try
        {
            _ = System.Globalization.CultureInfo.GetCultureInfo(culture);
            return true;
        }
        catch (System.Globalization.CultureNotFoundException)
        {
            return false;
        }
    }
}
