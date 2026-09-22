using Admin.Web.Identity;
using Admin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.Account;
using Volo.Abp.Identity;
using Volo.Abp.Users;
using AccountChangePasswordInput = Volo.Abp.Account.ChangePasswordInput;
using SignInResult = Microsoft.AspNetCore.Identity.SignInResult;
using IdentityUser = Volo.Abp.Identity.IdentityUser;

namespace Admin.Web.Areas.Admin.Controllers;

/// <summary>
/// 个人中心（自助线）。
/// 复用社区版内建 IProfileAppService（AbpAccountApplicationModule）读写本人资料与改密；
/// 改密前额外校验原密码（框架 ProfileAppService.ChangePasswordAsync 不校验原密码，
/// 自研后台必须补上这一层）。
/// 另承载 A.3 两步验证、A.7 账户关联/用户委托（社区版无对应 AppService，领域服务直调）。
/// 自助线不挂权限：仅允许操作 ICurrentUser 对应的本人资料。
/// </summary>
[Area("Admin")]
[Authorize]
public class MyProfileController : AdminAreaController
{
    private readonly IProfileAppService _profileAppService;
    private readonly IdentityUserManager _userManager;
    private readonly ICurrentUser _currentUser;
    private readonly IdentityLinkUserManager _linkUserManager;
    private readonly IdentityUserDelegationManager _delegationManager;
    private readonly IMemoryCache _cache;
    private readonly IHttpContextAccessor _httpContextAccessor;
    private readonly SignInManager<IdentityUser> _signInManager;

    /// <summary>待启用两步验证的临时密钥缓存前缀（10 分钟过期，键绑当前会话）。</summary>
    private const string TwoFactorKeyCachePrefix = "myprofile:2fa-key:";

    public MyProfileController(
        IProfileAppService profileAppService,
        IdentityUserManager userManager,
        ICurrentUser currentUser,
        IdentityLinkUserManager linkUserManager,
        IdentityUserDelegationManager delegationManager,
        IMemoryCache cache,
        IHttpContextAccessor httpContextAccessor,
        SignInManager<IdentityUser> signInManager,
        ILoggerFactory loggerFactory)
        : base(loggerFactory)
    {
        _profileAppService = profileAppService;
        _userManager = userManager;
        _currentUser = currentUser;
        _linkUserManager = linkUserManager;
        _delegationManager = delegationManager;
        _cache = cache;
        _httpContextAccessor = httpContextAccessor;
        _signInManager = signInManager;
    }

    /// <summary>个人中心页（整页，嵌在外壳 iframe 内）。</summary>
    public Task<IActionResult> Index()
    {
        return ExecuteViewAsync(async () =>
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
        });
    }

    /// <summary>更新个人资料（Email/姓名/手机号；并发令牌取自当前数据）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public Task<IActionResult> UpdateProfile(UpdateProfileInput input)
    {
        return ExecuteAsync(async () =>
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
        });
    }

    /// <summary>修改密码（校验原密码 + 两次一致性；成功后其他会话将随 SecurityStamp 校验失效）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public Task<IActionResult> ChangePassword(ChangePasswordFormInput input)
    {
        return ExecuteAsync(async () =>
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
        });
    }

    /// <summary>两步验证页（A.3，自助线）。</summary>
    public Task<IActionResult> TwoFactor()
    {
        return ExecuteViewAsync(async () =>
        {
            var user = await CurrentUserOrThrowAsync();

            return View(new TwoFactorViewModel
            {
                Enabled = await _userManager.GetTwoFactorEnabledAsync(user)
            });
        });
    }

    /// <summary>生成新的认证器密钥（重复调用会使旧密钥失效；密钥暂存缓存等待验证）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public Task<IActionResult> SetupTwoFactorKey()
    {
        return ExecuteAsync(async () =>
        {
            var user = await CurrentUserOrThrowAsync();

            // 规范做法（与 Identity UI 一致）：ResetAuthenticatorKeyAsync 落库后用 GetAuthenticatorKeyAsync 回读。
            // GenerateNewAuthenticatorKey() 只生成不存储，校验端读不到密钥会恒为 false。
            (await _userManager.ResetAuthenticatorKeyAsync(user)).CheckErrors();
            var key = await _userManager.GetAuthenticatorKeyAsync(user);

            if (string.IsNullOrEmpty(key))
            {
                return LayuiResult.Error("密钥生成失败，请重试");
            }

            // 安全戳已变更，刷新当前登录票据，避免被 SecurityStamp 校验登出
            await _signInManager.RefreshSignInAsync(user);

            // 密钥只放服务端缓存（绑当前会话，10 分钟），避免拼进页面被并发启用旧值
            var cacheKey = await GetTwoFactorCacheKeyAsync();
            _cache.Set(cacheKey, key, TimeSpan.FromMinutes(10));

            var email = user.Email ?? user.UserName ?? string.Empty;
            var issuer = "ADMIN-UI-PRO";
            var otpauthUri = $"otpauth://totp/{Uri.EscapeDataString(issuer)}:{Uri.EscapeDataString(email)}" +
                             $"?secret={key}&issuer={Uri.EscapeDataString(issuer)}&digits=6";

            return LayuiResult.OkData(new TwoFactorSetupDto
            {
                SharedKey = key,
                OtpauthUri = otpauthUri
            });
        });
    }

    /// <summary>验证动态码并启用两步验证；成功返回一次性恢复码。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public Task<IActionResult> EnableTwoFactor(EnableTwoFactorInput input)
    {
        return ExecuteAsync(async () =>
        {
            if (string.IsNullOrWhiteSpace(input.Code))
            {
                return LayuiResult.Error("请输入认证器动态码");
            }

            var user = await CurrentUserOrThrowAsync();
            var cacheKey = await GetTwoFactorCacheKeyAsync();

            if (!_cache.TryGetValue<string>(cacheKey, out var pendingKey))
            {
                return LayuiResult.Error("尚未生成密钥或已超时，请重新生成");
            }

            var valid = await _userManager.VerifyTwoFactorTokenAsync(
                user, TokenOptions.DefaultAuthenticatorProvider, input.Code.Trim());

            if (!valid)
            {
                return LayuiResult.Error("动态码不正确，请确认认证器时间与密钥后重试");
            }

            (await _userManager.SetTwoFactorEnabledAsync(user, true)).CheckErrors();
            await _signInManager.RefreshSignInAsync(user);

            var recoveryCodes = await _userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
            _cache.Remove(cacheKey);

            return LayuiResult.OkData(new { recoveryCodes });
        });
    }

    /// <summary>关闭两步验证（需原密码；关闭并作废恢复码）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public Task<IActionResult> DisableTwoFactor(DisableTwoFactorInput input)
    {
        return ExecuteAsync(async () =>
        {
            if (string.IsNullOrWhiteSpace(input.Password))
            {
                return LayuiResult.Error("请输入当前密码");
            }

            var user = await CurrentUserOrThrowAsync();

            if (!await _userManager.CheckPasswordAsync(user, input.Password))
            {
                return LayuiResult.Error("密码不正确");
            }

            (await _userManager.SetTwoFactorEnabledAsync(user, false)).CheckErrors();
            // 重置密钥，作废旧密钥与恢复码语义；并刷新票据
            (await _userManager.ResetAuthenticatorKeyAsync(user)).CheckErrors();
            await _signInManager.RefreshSignInAsync(user);

            return LayuiResult.Ok("两步验证已关闭");
        });
    }

    /// <summary>账户关联页（A.7）：列出与我直接关联的账户。</summary>
    public Task<IActionResult> LinkedAccounts()
    {
        return ExecuteViewAsync(async () =>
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

            return View(rows);
        });
    }

    /// <summary>解除关联（对方 UserId；关联为双向对称，任一方都可解除）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public Task<IActionResult> Unlink(UnlinkInput input)
    {
        return ExecuteAsync(async () =>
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
        });
    }

    /// <summary>用户委托页（A.7）：我委托出去的 + 委托给我的。</summary>
    public Task<IActionResult> Delegations()
    {
        return ExecuteViewAsync(async () =>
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
        });
    }

    /// <summary>新建委托：把我的权限在指定时间段委托给目标用户。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public Task<IActionResult> CreateDelegation(CreateDelegationInput input)
    {
        return ExecuteAsync(async () =>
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
        });
    }

    /// <summary>删除我的委托（只能删除自己作为发起方的）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public Task<IActionResult> DeleteDelegation(DeleteDelegationInput input)
    {
        return ExecuteAsync(async () =>
        {
            var me = CurrentUserInfoOrThrow();
            await _delegationManager.DeleteDelegationAsync(input.Id, me.Id);

            return LayuiResult.Ok("委托已删除");
        });
    }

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

    /// <summary>两步验证临时密钥的缓存键（绑当前会话 Cookie，会话换了密钥即失效）。</summary>
    private async Task<string> GetTwoFactorCacheKeyAsync()
    {
        var httpContext = _httpContextAccessor.HttpContext
            ?? throw new UserFriendlyException("未获取到当前请求上下文");

        var sessionId = httpContext.Request.Cookies[WebIdentitySessionService.CookieName]
            ?? throw new UserFriendlyException("未识别到当前会话，请重新登录");

        await Task.CompletedTask;
        return TwoFactorKeyCachePrefix + sessionId;
    }
}
