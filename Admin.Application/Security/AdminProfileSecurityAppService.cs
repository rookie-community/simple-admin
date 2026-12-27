using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Caching.Distributed;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Caching;
using Volo.Abp.Emailing;
using Volo.Abp.Identity;
using Volo.Abp.Localization;
using Volo.Abp.SettingManagement;
using Volo.Abp.Settings;
using Volo.Abp.Timing;
using Volo.Abp.Users;

namespace Admin.Security;

/// <summary>
/// 我的安全中心（自助端）：邮箱/手机确认、两步验证、我的会话、我的安全日志、个人偏好。
/// Web 个人中心与桌面端个人中心共用同一套逻辑（桌面端经 HttpApi 代理调用）。
/// 所有操作只针对 ICurrentUser 本人，不挂业务权限。
/// </summary>
public class AdminProfileSecurityAppService : ApplicationService, IAdminProfileSecurityAppService
{
    private const string TwoFactorIssuer = "ADMIN-UI-PRO";
    private static readonly TimeSpan EmailCodeLifetime = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan TwoFactorSetupLifetime = TimeSpan.FromMinutes(10);

    private readonly IdentityUserManager _userManager;
    private readonly ICurrentUser _currentUser;
    private readonly IIdentitySessionRepository _sessionRepository;
    private readonly IIdentitySecurityLogRepository _securityLogRepository;
    private readonly ISettingProvider _settingProvider;
    private readonly ISettingManager _settingManager;
    private readonly IEmailSender _emailSender;
    private readonly IAdminSmsSender _smsSender;
    private readonly IDistributedCache<EmailConfirmationCodeCacheItem, string> _emailCodeCache;
    private readonly IDistributedCache<TwoFactorSetupCacheItem, string> _twoFactorCache;

    public AdminProfileSecurityAppService(
        IdentityUserManager userManager,
        ICurrentUser currentUser,
        IIdentitySessionRepository sessionRepository,
        IIdentitySecurityLogRepository securityLogRepository,
        ISettingProvider settingProvider,
        ISettingManager settingManager,
        IEmailSender emailSender,
        IAdminSmsSender smsSender,
        IDistributedCache<EmailConfirmationCodeCacheItem, string> emailCodeCache,
        IDistributedCache<TwoFactorSetupCacheItem, string> twoFactorCache)
    {
        _userManager = userManager;
        _currentUser = currentUser;
        _sessionRepository = sessionRepository;
        _securityLogRepository = securityLogRepository;
        _settingProvider = settingProvider;
        _settingManager = settingManager;
        _emailSender = emailSender;
        _smsSender = smsSender;
        _emailCodeCache = emailCodeCache;
        _twoFactorCache = twoFactorCache;
    }

    // ---------------------------------------------------------------
    // 概览 / 外部登录
    // ---------------------------------------------------------------

    [Authorize]
    public virtual async Task<MySecurityInfoDto> GetAsync()
    {
        var user = await GetCurrentUserAsync();
        var logins = await _userManager.GetLoginsAsync(user);

        return new MySecurityInfoDto
        {
            UserId = user.Id,
            UserName = user.UserName ?? string.Empty,
            Email = user.Email,
            EmailConfirmed = user.EmailConfirmed,
            PhoneNumber = user.PhoneNumber,
            PhoneNumberConfirmed = user.PhoneNumberConfirmed,
            TwoFactorEnabled = await _userManager.GetTwoFactorEnabledAsync(user),
            HasPassword = await _userManager.HasPasswordAsync(user),
            IsExternal = logins.Count > 0,
            Logins = logins.Select(x => new AdminUserLoginDto
            {
                LoginProvider = x.LoginProvider,
                ProviderDisplayName = x.ProviderDisplayName ?? x.LoginProvider,
                ProviderKey = x.ProviderKey
            }).ToList()
        };
    }

    [Authorize]
    public virtual async Task RemoveExternalLoginAsync(RemoveMyExternalLoginInput input)
    {
        var user = await GetCurrentUserAsync();
        var logins = await _userManager.GetLoginsAsync(user);
        var hasPassword = await _userManager.HasPasswordAsync(user);

        // 至少保留一种登录方式：未设置密码时不允许解绑唯一的外部登录
        if (!hasPassword && logins.Count <= 1)
        {
            throw new UserFriendlyException("至少保留一种登录方式：当前帐号未设置密码，不能解绑唯一的外部登录");
        }

        EnsureSucceeded(await _userManager.RemoveLoginAsync(user, input.LoginProvider, input.ProviderKey));
    }

    // ---------------------------------------------------------------
    // 邮箱确认（6 位验证码，邮件发送；缓存保存 Identity 确认令牌 + 验证码）
    // ---------------------------------------------------------------

    [Authorize]
    public virtual Task<ConfirmCodeSentDto> SendEmailConfirmCodeAsync()
    {
        return SendEmailConfirmCodeCoreAsync(() => GetCurrentUserAsync());
    }

    public virtual Task<ConfirmCodeSentDto> SendEmailConfirmCodeByEmailAsync(SendEmailConfirmCodeByEmailInput input)
    {
        return SendEmailConfirmCodeCoreAsync(async () =>
        {
            var email = input.Email?.Trim() ?? string.Empty;
            var user = await _userManager.FindByEmailAsync(email);
            if (user == null)
            {
                throw new UserFriendlyException("该邮箱未注册任何帐号");
            }

            return user;
        });
    }

    [Authorize]
    public virtual Task ConfirmEmailAsync(ConfirmCodeInput input)
    {
        return ConfirmEmailCodeCoreAsync(() => GetCurrentUserAsync(), input.Code);
    }

    public virtual Task ConfirmEmailByEmailAsync(ConfirmEmailByEmailInput input)
    {
        return ConfirmEmailCodeCoreAsync(async () =>
        {
            var user = await _userManager.FindByEmailAsync(input.Email?.Trim() ?? string.Empty);
            if (user == null)
            {
                throw new UserFriendlyException("该邮箱未注册任何帐号");
            }

            return user;
        }, input.Code);
    }

    private async Task<ConfirmCodeSentDto> SendEmailConfirmCodeCoreAsync(Func<Task<IdentityUser>> resolveUser)
    {
        var user = await resolveUser();

        if (string.IsNullOrWhiteSpace(user.Email))
        {
            throw new UserFriendlyException("请先在个人资料中填写邮箱地址");
        }

        if (user.EmailConfirmed)
        {
            throw new UserFriendlyException("邮箱已验证，无需重复验证");
        }

        var token = await _userManager.GenerateEmailConfirmationTokenAsync(user);
        var code = RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

        await _emailCodeCache.SetAsync(
            user.Id.ToString(),
            new EmailConfirmationCodeCacheItem { Token = token, Code = code, Attempts = 0 },
            new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = EmailCodeLifetime
            });

        await _emailSender.SendAsync(
            user.Email!,
            "邮箱确认验证码",
            $"<p>您好，{System.Net.WebUtility.HtmlEncode(user.UserName ?? string.Empty)}：</p>" +
            $"<p>您的邮箱确认验证码为：<b style=\"font-size:18px;letter-spacing:2px;\">{code}</b></p>" +
            $"<p>验证码 30 分钟内有效，请勿转发给他人。</p>",
            isBodyHtml: true);

        return new ConfirmCodeSentDto
        {
            Target = MaskEmail(user.Email!),
            ExpiresInSeconds = (int)EmailCodeLifetime.TotalSeconds
        };
    }

    private async Task ConfirmEmailCodeCoreAsync(Func<Task<IdentityUser>> resolveUser, string? rawCode)
    {
        var user = await resolveUser();
        var key = user.Id.ToString();
        var cache = await _emailCodeCache.GetAsync(key);

        if (cache == null || string.IsNullOrEmpty(cache.Code))
        {
            throw new UserFriendlyException("验证码已过期，请重新获取");
        }

        if (!string.Equals(cache.Code, rawCode?.Trim(), StringComparison.Ordinal))
        {
            cache.Attempts++;
            if (cache.Attempts >= 5)
            {
                await _emailCodeCache.RemoveAsync(key);
                throw new UserFriendlyException("验证码错误次数过多，请重新获取");
            }

            await _emailCodeCache.SetAsync(
                key,
                cache,
                new DistributedCacheEntryOptions
                {
                    AbsoluteExpirationRelativeToNow = EmailCodeLifetime
                });

            throw new UserFriendlyException("验证码不正确");
        }

        var result = await _userManager.ConfirmEmailAsync(user, cache.Token);
        if (!result.Succeeded)
        {
            throw new UserFriendlyException("验证码已失效，请重新获取：" + JoinErrors(result));
        }

        await _emailCodeCache.RemoveAsync(key);
    }

    // ---------------------------------------------------------------
    // 手机号确认（Identity 手机验证令牌，短信发送）
    // ---------------------------------------------------------------

    [Authorize]
    public virtual async Task<ConfirmCodeSentDto> SendPhoneConfirmCodeAsync()
    {
        var user = await GetCurrentUserAsync();

        if (string.IsNullOrWhiteSpace(user.PhoneNumber))
        {
            throw new UserFriendlyException("请先在个人资料中填写手机号");
        }

        if (user.PhoneNumberConfirmed)
        {
            throw new UserFriendlyException("手机号已验证，无需重复验证");
        }

        var code = await _userManager.GenerateChangePhoneNumberTokenAsync(user, user.PhoneNumber);

        await _smsSender.SendAsync(
            user.PhoneNumber,
            $"您的手机号验证码为 {code}，请勿泄漏给他人。");

        return new ConfirmCodeSentDto
        {
            Target = MaskPhone(user.PhoneNumber),
            // 短信验证码为一次性随机码，有效期由身份模块令牌配置控制；0 表示前端不展示具体秒数
            ExpiresInSeconds = 0
        };
    }

    [Authorize]
    public virtual async Task ConfirmPhoneAsync(ConfirmCodeInput input)
    {
        var user = await GetCurrentUserAsync();

        if (string.IsNullOrWhiteSpace(user.PhoneNumber))
        {
            throw new UserFriendlyException("请先在个人资料中填写手机号");
        }

        var code = input.Code?.Trim() ?? string.Empty;

        // 注意：ABP 10 将 TokenOptions.DefaultPhoneProvider 替换为「单次有效」的随机短信码提供程序
        // （AbpPhoneNumberTwoFactorTokenProvider）。ChangePhoneNumberAsync 内部会校验并消耗该令牌，
        // 因此这里不能再先调用 VerifyChangePhoneNumberTokenAsync（会提前消耗令牌导致校验必失败）。
        var result = await _userManager.ChangePhoneNumberAsync(user, user.PhoneNumber, code);
        if (!result.Succeeded)
        {
            throw new UserFriendlyException("验证码不正确或已过期，请重新获取");
        }
    }

    // ---------------------------------------------------------------
    // 两步验证（认证器 TOTP）
    // ---------------------------------------------------------------

    [Authorize]
    public virtual async Task<TwoFactorSetupDto> SetupTwoFactorAsync()
    {
        var user = await GetCurrentUserAsync();

        var key = await _userManager.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(key))
        {
            // 首次设置：生成并落库（ResetAuthenticatorKeyAsync 会更新安全戳）
            EnsureSucceeded(await _userManager.ResetAuthenticatorKeyAsync(user));
            key = await _userManager.GetAuthenticatorKeyAsync(user);
        }

        if (string.IsNullOrEmpty(key))
        {
            throw new UserFriendlyException("认证器密钥生成失败，请重试");
        }

        await _twoFactorCache.SetAsync(
            user.Id.ToString(),
            new TwoFactorSetupCacheItem { Key = key },
            new DistributedCacheEntryOptions
            {
                AbsoluteExpirationRelativeToNow = TwoFactorSetupLifetime
            });

        var email = user.Email ?? user.UserName ?? string.Empty;
        var otpauthUri = $"otpauth://totp/{Uri.EscapeDataString(TwoFactorIssuer)}:{Uri.EscapeDataString(email)}" +
                         $"?secret={key}&issuer={Uri.EscapeDataString(TwoFactorIssuer)}&digits=6";

        return new TwoFactorSetupDto
        {
            SharedKey = key,
            OtpauthUri = otpauthUri,
            Enabled = await _userManager.GetTwoFactorEnabledAsync(user)
        };
    }

    [Authorize]
    public virtual async Task<EnableTwoFactorResultDto> EnableTwoFactorAsync(EnableTwoFactorInput input)
    {
        var user = await GetCurrentUserAsync();
        var code = input.Code?.Trim() ?? string.Empty;

        if (code.Length == 0)
        {
            throw new UserFriendlyException("请输入认证器动态码");
        }

        var key = await _userManager.GetAuthenticatorKeyAsync(user);
        if (string.IsNullOrEmpty(key))
        {
            throw new UserFriendlyException("请先生成认证器密钥");
        }

        var valid = await _userManager.VerifyTwoFactorTokenAsync(
            user, TokenOptions.DefaultAuthenticatorProvider, code);

        if (!valid)
        {
            throw new UserFriendlyException("动态码不正确，请确认认证器时间与密钥后重试");
        }

        EnsureSucceeded(await _userManager.SetTwoFactorEnabledAsync(user, true));

        var recoveryCodes = await _userManager.GenerateNewTwoFactorRecoveryCodesAsync(user, 10);
        await _twoFactorCache.RemoveAsync(user.Id.ToString());

        return new EnableTwoFactorResultDto
        {
            RecoveryCodes = recoveryCodes?.ToList() ?? new List<string>()
        };
    }

    [Authorize]
    public virtual async Task DisableTwoFactorAsync(DisableTwoFactorInput input)
    {
        var user = await GetCurrentUserAsync();
        var hasPassword = await _userManager.HasPasswordAsync(user);

        if (hasPassword)
        {
            if (string.IsNullOrWhiteSpace(input.Password) ||
                !await _userManager.CheckPasswordAsync(user, input.Password))
            {
                throw new UserFriendlyException("密码不正确");
            }
        }

        EnsureSucceeded(await _userManager.SetTwoFactorEnabledAsync(user, false));
        EnsureSucceeded(await _userManager.ResetAuthenticatorKeyAsync(user));
        await _userManager.ResetRecoveryCodesAsync(user);
        await _twoFactorCache.RemoveAsync(user.Id.ToString());
    }

    // ---------------------------------------------------------------
    // 我的登录会话
    // ---------------------------------------------------------------

    [Authorize]
    public virtual async Task<List<MySessionDto>> GetSessionsAsync(GetMySessionsInput input)
    {
        var user = await GetCurrentUserAsync();
        var sessions = await _sessionRepository.GetListAsync(sorting: "SignedIn DESC", userId: user.Id);

        return sessions.Select(x => MapSession(x, input?.CurrentSessionId)).ToList();
    }

    [Authorize]
    public virtual async Task RevokeSessionAsync(RevokeMySessionInput input)
    {
        var user = await GetCurrentUserAsync();
        var session = await _sessionRepository.FindAsync(input.SessionId);

        if (session == null || session.UserId != user.Id)
        {
            throw new UserFriendlyException("会话不存在或已失效");
        }

        await _sessionRepository.DeleteAsync(session);
    }

    [Authorize]
    public virtual async Task RevokeOtherSessionsAsync(RevokeOtherMySessionsInput input)
    {
        var user = await GetCurrentUserAsync();
        var sessions = await _sessionRepository.GetListAsync(sorting: "SignedIn DESC", userId: user.Id);

        foreach (var session in sessions)
        {
            if (!string.IsNullOrEmpty(input?.CurrentSessionId) &&
                string.Equals(session.SessionId, input.CurrentSessionId, StringComparison.Ordinal))
            {
                continue;
            }

            await _sessionRepository.DeleteAsync(session);
        }
    }

    // ---------------------------------------------------------------
    // 我的安全日志（仅本人）
    // ---------------------------------------------------------------

    [Authorize]
    public virtual async Task<PagedResultDto<MySecurityLogDto>> GetSecurityLogsAsync(GetMySecurityLogsInput input)
    {
        var user = await GetCurrentUserAsync();

        var maxResultCount = input.MaxResultCount <= 0 ? 20 : input.MaxResultCount;
        var skipCount = input.SkipCount < 0 ? 0 : input.SkipCount;

        var logs = await _securityLogRepository.GetListAsync(
            sorting: "CreationTime DESC",
            maxResultCount: maxResultCount,
            skipCount: skipCount,
            startTime: input.StartTime,
            endTime: input.EndTime,
            userId: user.Id);

        var totalCount = await _securityLogRepository.GetCountAsync(
            startTime: input.StartTime,
            endTime: input.EndTime,
            userId: user.Id);

        return new PagedResultDto<MySecurityLogDto>(
            totalCount,
            logs.Select(x => new MySecurityLogDto
            {
                Id = x.Id,
                Action = x.Action,
                Identity = x.Identity,
                UserName = x.UserName,
                ClientIpAddress = x.ClientIpAddress,
                ClientId = x.ClientId,
                BrowserInfo = x.BrowserInfo,
                ApplicationName = x.ApplicationName,
                CreationTime = x.CreationTime
            }).ToList());
    }

    // ---------------------------------------------------------------
    // 个人偏好（用户级设置：时区 / 界面语言）
    // ---------------------------------------------------------------

    [Authorize]
    public virtual async Task<MyPreferencesDto> GetPreferencesAsync()
    {
        var timeZone = await _settingProvider.GetOrNullAsync(TimingSettingNames.TimeZone) ?? string.Empty;
        var language = await _settingProvider.GetOrNullAsync(LocalizationSettingNames.DefaultLanguage) ?? string.Empty;

        var dto = new MyPreferencesDto
        {
            TimeZone = timeZone,
            DefaultLanguage = language,
            TimeZones = BuildTimeZoneOptions(timeZone),
            Languages = BuildLanguageOptions(language)
        };

        return dto;
    }

    [Authorize]
    public virtual async Task SavePreferencesAsync(SaveMyPreferencesInput input)
    {
        var user = await GetCurrentUserAsync();

        var timeZone = input.TimeZone?.Trim();
        if (string.IsNullOrEmpty(timeZone))
        {
            await _settingManager.SetForUserAsync(user.Id, TimingSettingNames.TimeZone, null!);
        }
        else
        {
            if (!TimeZoneInfo.TryFindSystemTimeZoneById(timeZone, out _))
            {
                throw new UserFriendlyException($"无效的时区：{timeZone}");
            }

            await _settingManager.SetForUserAsync(user.Id, TimingSettingNames.TimeZone, timeZone);
        }

        var language = input.DefaultLanguage?.Trim();
        if (string.IsNullOrEmpty(language))
        {
            await _settingManager.SetForUserAsync(user.Id, LocalizationSettingNames.DefaultLanguage, null!);
        }
        else
        {
            var allowed = BuildLanguageOptions(null).Any(x => x.Value == language);
            if (!allowed)
            {
                throw new UserFriendlyException($"不支持的界面语言：{language}");
            }

            await _settingManager.SetForUserAsync(user.Id, LocalizationSettingNames.DefaultLanguage, language);
        }
    }

    // ---------------------------------------------------------------
    // 内部助手
    // ---------------------------------------------------------------

    private async Task<IdentityUser> GetCurrentUserAsync()
    {
        if (_currentUser.Id == null)
        {
            throw new UserFriendlyException("未获取到当前登录用户");
        }

        return await _userManager.GetByIdAsync(_currentUser.Id.Value);
    }

    private static MySessionDto MapSession(IdentitySession session, string? currentSessionId)
    {
        return new MySessionDto
        {
            SessionId = session.SessionId,
            Device = session.Device,
            DeviceInfo = session.DeviceInfo,
            ClientId = session.ClientId,
            IpAddresses = session.IpAddresses,
            SignedIn = session.SignedIn,
            LastAccessed = session.LastAccessed,
            IsCurrent = !string.IsNullOrEmpty(currentSessionId) &&
                        string.Equals(session.SessionId, currentSessionId, StringComparison.Ordinal)
        };
    }

    private static List<LanguageOptionDto> BuildLanguageOptions(string? current)
    {
        var options = new List<LanguageOptionDto>
        {
            new() { Value = "zh-Hans", DisplayName = "简体中文" },
            new() { Value = "zh-Hant", DisplayName = "繁體中文" },
            new() { Value = "en", DisplayName = "English" }
        };

        return options;
    }

    private static List<LanguageOptionDto> BuildTimeZoneOptions(string? current)
    {
        var ids = new[]
        {
            "UTC",
            "Asia/Shanghai",
            "Asia/Hong_Kong",
            "Asia/Taipei",
            "Asia/Tokyo",
            "Europe/London",
            "America/New_York"
        };

        return ids.Select(x => new LanguageOptionDto { Value = x, DisplayName = x }).ToList();
    }

    private static string MaskEmail(string email)
    {
        var at = email.IndexOf('@');
        if (at <= 1)
        {
            return email;
        }

        return email[0] + new string('*', Math.Max(1, at - 2)) + email[(at - 1)..];
    }

    private static string MaskPhone(string phone)
    {
        if (phone.Length <= 4)
        {
            return phone;
        }

        return phone[..3] + new string('*', Math.Max(1, phone.Length - 7)) + phone[^4..];
    }

    private static string JoinErrors(IdentityResult result)
    {
        return string.Join("；", result.Errors.Select(e => e.Description).Distinct());
    }

    private static void EnsureSucceeded(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new UserFriendlyException(string.Join("；", result.Errors.Select(e => e.Description).Distinct()));
        }
    }
}
