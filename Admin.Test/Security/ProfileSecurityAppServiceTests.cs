using System.Security.Claims;
using System.Security.Cryptography;
using Admin.Security;
using Admin.Test.Fakes;
using Microsoft.AspNetCore.Identity;
using Volo.Abp;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.Localization;
using Volo.Abp.Security.Claims;
using Volo.Abp.SecurityLog;
using Volo.Abp.SettingManagement;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace Admin.Test.Security;

/// <summary>
/// 自助端安全中心（IAdminProfileSecurityAppService）集成测试：真实读写数据库。
/// 覆盖：邮箱/手机确认（含匿名按邮箱确认）、两步验证（认证器 TOTP）、我的会话、我的安全日志、偏好设置。
/// 通过 ICurrentPrincipalAccessor.Change 临时切换“当前登录用户”，测试结束恢复。
/// </summary>
[TestClass]
public class ProfileSecurityAppServiceTests : AdminTestBase
{
    private const string StrongPassword = "1q2w3E*AbcX";

    private readonly IAdminProfileSecurityAppService _profileSecurity;
    private readonly IIdentityUserAppService _userAppService;
    private readonly IdentityUserManager _userManager;
    private readonly ICurrentPrincipalAccessor _principalAccessor;
    private readonly IIdentitySessionRepository _sessionRepository;
    private readonly IIdentitySecurityLogRepository _securityLogRepository;
    private readonly ISettingManager _settingManager;
    private readonly IGuidGenerator _guidGenerator;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    public ProfileSecurityAppServiceTests()
    {
        _profileSecurity = GetRequiredService<IAdminProfileSecurityAppService>();
        _userAppService = GetRequiredService<IIdentityUserAppService>();
        _userManager = GetRequiredService<IdentityUserManager>();
        _principalAccessor = GetRequiredService<ICurrentPrincipalAccessor>();
        _sessionRepository = GetRequiredService<IIdentitySessionRepository>();
        _securityLogRepository = GetRequiredService<IIdentitySecurityLogRepository>();
        _settingManager = GetRequiredService<ISettingManager>();
        _guidGenerator = GetRequiredService<IGuidGenerator>();
        _unitOfWorkManager = GetRequiredService<IUnitOfWorkManager>();
    }

    private async Task<IdentityUserDto> CreateUserAsync(string prefix)
    {
        var userName = $"{prefix}_{Guid.NewGuid():N}";
        return await _userAppService.CreateAsync(new IdentityUserCreateDto
        {
            UserName = userName,
            Email = $"{userName}@example.com",
            Password = StrongPassword,
            RoleNames = Array.Empty<string>()
        });
    }

    private IDisposable SignInAs(Guid userId, string userName)
    {
        return _principalAccessor.Change(new ClaimsPrincipal(new ClaimsIdentity(new[]
        {
            new Claim(AbpClaimTypes.UserId, userId.ToString()),
            new Claim(AbpClaimTypes.UserName, userName),
            new Claim(AbpClaimTypes.Name, userName)
        }, "TestAuthenticationType")));
    }

    // ------------------------------------------------------------------
    // 邮箱确认
    // ------------------------------------------------------------------

    [TestMethod]
    public async Task ConfirmEmail_Should_Verify_With_Code_From_Email()
    {
        var user = await CreateUserAsync("itest_pf_email");
        var email = user.Email!;
        try
        {
            using (SignInAs(user.Id, user.UserName!))
            {
                var sent = await _profileSecurity.SendEmailConfirmCodeAsync();
                Assert.IsTrue(sent.Target.Contains('@'), "应返回脱敏后的目标邮箱。");
                Assert.IsTrue(sent.ExpiresInSeconds > 0);

                var code = FakeEmailSender.FindCode(email);
                Assert.IsNotNull(code, "邮件正文应包含 6 位验证码。");

                var wrongCode = code == "000000" ? "111111" : "000000";
                await Assert.ThrowsAsync<UserFriendlyException>(async () =>
                {
                    await _profileSecurity.ConfirmEmailAsync(new ConfirmCodeInput { Code = wrongCode });
                });

                await _profileSecurity.ConfirmEmailAsync(new ConfirmCodeInput { Code = code });

                var info = await _profileSecurity.GetAsync();
                Assert.IsTrue(info.EmailConfirmed, "确认后邮箱应标记为已验证。");
            }
        }
        finally
        {
            FakeEmailSender.Clear(email);
            await _userAppService.DeleteAsync(user.Id);
        }
    }

    [TestMethod]
    public async Task Anonymous_ConfirmEmail_By_Email_Should_Work_Without_SignIn()
    {
        var user = await CreateUserAsync("itest_pf_anon");
        var email = user.Email!;
        try
        {
            // 不切换身份：模拟未登录用户按邮箱获取验证码
            var sent = await _profileSecurity.SendEmailConfirmCodeByEmailAsync(new SendEmailConfirmCodeByEmailInput { Email = email });
            Assert.IsTrue(sent.Target.Contains('@'));

            var code = FakeEmailSender.FindCode(email);
            Assert.IsNotNull(code, "邮件正文应包含 6 位验证码。");

            await _profileSecurity.ConfirmEmailByEmailAsync(new ConfirmEmailByEmailInput { Email = email, Code = code! });

            var fromAppService = await _userAppService.GetAsync(user.Id);
            Assert.IsTrue(fromAppService.EmailConfirmed, "匿名确认后邮箱应标记为已验证。");
        }
        finally
        {
            FakeEmailSender.Clear(email);
            await _userAppService.DeleteAsync(user.Id);
        }
    }

    // ------------------------------------------------------------------
    // 手机确认
    // ------------------------------------------------------------------

    [TestMethod]
    public async Task ConfirmPhone_Should_Verify_With_Code_From_Sms()
    {
        var user = await CreateUserAsync("itest_pf_phone");
        var phoneNumber = "13" + Random.Shared.NextInt64(100000000, 999999999).ToString();
        try
        {
            var entity = await _userManager.GetByIdAsync(user.Id);
            Assert.IsTrue((await _userManager.SetPhoneNumberAsync(entity, phoneNumber)).Succeeded);

            using (SignInAs(user.Id, user.UserName!))
            {
                await _profileSecurity.SendPhoneConfirmCodeAsync();

                var code = FakeAdminSmsSender.FindCode(phoneNumber);
                Assert.IsNotNull(code, "短信内容应包含 6 位验证码。");

                var wrongCode = code == "000000" ? "111111" : "000000";
                await Assert.ThrowsAsync<UserFriendlyException>(async () =>
                {
                    await _profileSecurity.ConfirmPhoneAsync(new ConfirmCodeInput { Code = wrongCode });
                });

                // ABP 10 的手机验证码为一次性随机码：重新获取后再确认
                await _profileSecurity.SendPhoneConfirmCodeAsync();
                var latestCode = FakeAdminSmsSender.FindCode(phoneNumber);
                Assert.IsNotNull(latestCode, "重新发送后短信应包含新的验证码。");

                await _profileSecurity.ConfirmPhoneAsync(new ConfirmCodeInput { Code = latestCode! });

                var info = await _profileSecurity.GetAsync();
                Assert.IsTrue(info.PhoneNumberConfirmed, "确认后手机号应标记为已验证。");
            }
        }
        finally
        {
            FakeAdminSmsSender.Clear(phoneNumber);
            await _userAppService.DeleteAsync(user.Id);
        }
    }

    // ------------------------------------------------------------------
    // 两步验证（认证器 TOTP）
    // ------------------------------------------------------------------

    [TestMethod]
    public async Task TwoFactor_Should_Setup_Enable_And_Disable_With_Password()
    {
        var user = await CreateUserAsync("itest_pf_2fa");
        try
        {
            using (SignInAs(user.Id, user.UserName!))
            {
                var setup = await _profileSecurity.SetupTwoFactorAsync();
                Assert.IsFalse(string.IsNullOrEmpty(setup.SharedKey), "应返回认证器密钥。");
                Assert.IsTrue(setup.OtpauthUri.StartsWith("otpauth://totp/", StringComparison.Ordinal), "应返回 otpauth 地址。");
                Assert.IsFalse(setup.Enabled, "初始状态不应为已启用。");

                var validCode = ComputeTotp(setup.SharedKey, DateTime.UtcNow);
                var invalidCode = validCode == "000000" ? "111111" : "000000";
                await Assert.ThrowsAsync<UserFriendlyException>(async () =>
                {
                    await _profileSecurity.EnableTwoFactorAsync(new EnableTwoFactorInput { Code = invalidCode });
                });

                var enabled = await _profileSecurity.EnableTwoFactorAsync(new EnableTwoFactorInput { Code = validCode });
                Assert.AreEqual(10, enabled.RecoveryCodes.Count, "启用时应生成 10 个恢复码。");
                Assert.IsTrue((await _profileSecurity.GetAsync()).TwoFactorEnabled, "启用后两步验证状态应为 true。");

                // 密码错误不能关闭
                await Assert.ThrowsAsync<UserFriendlyException>(async () =>
                {
                    await _profileSecurity.DisableTwoFactorAsync(new DisableTwoFactorInput { Password = "WrongPassword1!" });
                });

                await _profileSecurity.DisableTwoFactorAsync(new DisableTwoFactorInput { Password = StrongPassword });
                Assert.IsFalse((await _profileSecurity.GetAsync()).TwoFactorEnabled, "关闭后两步验证状态应为 false。");
            }
        }
        finally
        {
            await _userAppService.DeleteAsync(user.Id);
        }
    }

    // ------------------------------------------------------------------
    // 我的会话
    // ------------------------------------------------------------------

    [TestMethod]
    public async Task MySessions_Should_Mark_Current_And_Allow_Revoke()
    {
        var user = await CreateUserAsync("itest_pf_sess");
        var currentSessionId = Guid.NewGuid().ToString();
        var otherSessionId = Guid.NewGuid().ToString();

        await _sessionRepository.InsertAsync(new IdentitySession(
            Guid.NewGuid(), currentSessionId, "Web", "itest-current", user.Id, null, "Admin_App", "127.0.0.1", DateTime.Now), autoSave: true);
        await _sessionRepository.InsertAsync(new IdentitySession(
            Guid.NewGuid(), otherSessionId, "Mobile", "itest-other", user.Id, null, "Admin_App", "127.0.0.2", DateTime.Now), autoSave: true);

        try
        {
            using (SignInAs(user.Id, user.UserName!))
            {
                var sessions = await _profileSecurity.GetSessionsAsync(new GetMySessionsInput { CurrentSessionId = currentSessionId });
                Assert.AreEqual(2, sessions.Count, "应返回本人的 2 个会话。");
                Assert.IsTrue(sessions.Single(x => x.SessionId == currentSessionId).IsCurrent, "当前会话应标记 IsCurrent。");
                Assert.IsFalse(sessions.Single(x => x.SessionId == otherSessionId).IsCurrent);

                // 注销其他会话：仅保留当前会话
                await _profileSecurity.RevokeOtherSessionsAsync(new RevokeOtherMySessionsInput { CurrentSessionId = currentSessionId });
                var afterOthers = await _profileSecurity.GetSessionsAsync(new GetMySessionsInput { CurrentSessionId = currentSessionId });
                Assert.AreEqual(1, afterOthers.Count, "注销其他会话后应只剩当前会话。");
                Assert.AreEqual(currentSessionId, afterOthers[0].SessionId);

                // 注销当前会话
                await _profileSecurity.RevokeSessionAsync(new RevokeMySessionInput
                {
                    SessionId = currentSessionId,
                    CurrentSessionId = currentSessionId
                });
                var afterCurrent = await _profileSecurity.GetSessionsAsync(new GetMySessionsInput { CurrentSessionId = currentSessionId });
                Assert.AreEqual(0, afterCurrent.Count, "注销后不应再有会话。");

                // 不存在的会话应报错
                await Assert.ThrowsAsync<UserFriendlyException>(async () =>
                {
                    await _profileSecurity.RevokeSessionAsync(new RevokeMySessionInput { SessionId = Guid.NewGuid().ToString() });
                });
            }
        }
        finally
        {
            await _userAppService.DeleteAsync(user.Id);
        }
    }

    // ------------------------------------------------------------------
    // 我的安全日志
    // ------------------------------------------------------------------

    [TestMethod]
    public async Task MySecurityLogs_Should_Return_Only_Current_User_Logs()
    {
        var user = await CreateUserAsync("itest_pf_log");
        var otherUser = await CreateUserAsync("itest_pf_log2");
        var action = "ItestAction_" + Guid.NewGuid().ToString("N")[..8];

        var myLog = new IdentitySecurityLog(_guidGenerator, new SecurityLogInfo
        {
            ApplicationName = "Admin",
            Identity = user.Id.ToString(),
            Action = action,
            UserId = user.Id,
            UserName = user.UserName,
            TenantName = string.Empty,
            ClientId = "Admin_App",
            CorrelationId = "itest",
            ClientIpAddress = "127.0.0.1",
            BrowserInfo = "itest-browser",
            CreationTime = DateTime.Now
        });
        var otherLog = new IdentitySecurityLog(_guidGenerator, new SecurityLogInfo
        {
            ApplicationName = "Admin",
            Identity = otherUser.Id.ToString(),
            Action = action,
            UserId = otherUser.Id,
            UserName = otherUser.UserName,
            TenantName = string.Empty,
            ClientId = "Admin_App",
            CorrelationId = "itest",
            ClientIpAddress = "127.0.0.1",
            BrowserInfo = "itest-browser",
            CreationTime = DateTime.Now
        });

        await _securityLogRepository.InsertAsync(myLog, autoSave: true);
        await _securityLogRepository.InsertAsync(otherLog, autoSave: true);

        try
        {
            using (SignInAs(user.Id, user.UserName!))
            {
                var result = await _profileSecurity.GetSecurityLogsAsync(new GetMySecurityLogsInput { MaxResultCount = 20 });
                Assert.IsTrue(result.Items.Any(x => x.Action == action), "应包含本人的安全日志。");
                Assert.IsTrue(result.Items.All(x => x.UserName != otherUser.UserName), "不应返回其他用户的安全日志。");
            }
        }
        finally
        {
            await _securityLogRepository.DeleteAsync(myLog, autoSave: true);
            await _securityLogRepository.DeleteAsync(otherLog, autoSave: true);
            await _userAppService.DeleteAsync(user.Id);
            await _userAppService.DeleteAsync(otherUser.Id);
        }
    }

    // ------------------------------------------------------------------
    // 偏好设置（用户级设置：时区 / 界面语言）
    // ------------------------------------------------------------------

    [TestMethod]
    public async Task Preferences_Should_Save_Read_And_Clear_Per_User()
    {
        var user = await CreateUserAsync("itest_pf_pref");
        try
        {
            using (SignInAs(user.Id, user.UserName!))
            {
                await _profileSecurity.SavePreferencesAsync(new SaveMyPreferencesInput
                {
                    TimeZone = "Asia/Shanghai",
                    DefaultLanguage = "en"
                });

                var saved = await _profileSecurity.GetPreferencesAsync();
                Assert.AreEqual("Asia/Shanghai", saved.TimeZone, "时区应按用户级设置读回。");
                Assert.AreEqual("en", saved.DefaultLanguage, "界面语言应按用户级设置读回。");
                Assert.IsTrue(saved.TimeZones.Any(x => x.Value == "Asia/Shanghai"), "可选时区应包含读取值。");
                Assert.IsTrue(saved.Languages.Any(x => x.Value == "en"), "可选语言应包含读取值。");

                // 非法时区应被拒绝
                await Assert.ThrowsAsync<UserFriendlyException>(async () =>
                {
                    await _profileSecurity.SavePreferencesAsync(new SaveMyPreferencesInput
                    {
                        TimeZone = "Not/AZone",
                        DefaultLanguage = "en"
                    });
                });

                // 传空值：清除用户级设置（回落系统默认）
                await _profileSecurity.SavePreferencesAsync(new SaveMyPreferencesInput
                {
                    TimeZone = null,
                    DefaultLanguage = null
                });

                var cleared = await _profileSecurity.GetPreferencesAsync();
                Assert.AreNotEqual("Asia/Shanghai", cleared.TimeZone, "清除后不应再返回用户级时区。");
                Assert.AreNotEqual("en", cleared.DefaultLanguage, "清除后不应再返回用户级语言。");
            }
        }
        finally
        {
            // 清理可能残留的用户级设置
            await _settingManager.SetForUserAsync(user.Id, TimingSettingNames.TimeZone, null!);
            await _settingManager.SetForUserAsync(user.Id, LocalizationSettingNames.DefaultLanguage, null!);
            await _userAppService.DeleteAsync(user.Id);
        }
    }

    // ------------------------------------------------------------------
    // TOTP 计算（与 AuthenticatorTokenProvider 规则一致：HMAC-SHA1 / 30 秒步长 / 6 位）
    // ------------------------------------------------------------------

    private static string ComputeTotp(string base32Key, DateTime utcTime)
    {
        var key = Base32Decode(base32Key.Replace(" ", string.Empty).ToUpperInvariant());
        var timeStep = (long)(utcTime - DateTime.UnixEpoch).TotalSeconds / 30;

        var counter = BitConverter.GetBytes(timeStep);
        if (BitConverter.IsLittleEndian)
        {
            Array.Reverse(counter);
        }

        using var hmac = new HMACSHA1(key);
        var hash = hmac.ComputeHash(counter);

        var offset = hash[^1] & 0x0F;
        var binary = ((hash[offset] & 0x7F) << 24)
                     | ((hash[offset + 1] & 0xFF) << 16)
                     | ((hash[offset + 2] & 0xFF) << 8)
                     | (hash[offset + 3] & 0xFF);

        return (binary % 1_000_000).ToString("D6");
    }

    private static byte[] Base32Decode(string input)
    {
        const string alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
        var output = new List<byte>();
        var buffer = 0;
        var bitsLeft = 0;

        foreach (var c in input)
        {
            var value = alphabet.IndexOf(c);
            if (value < 0)
            {
                continue;
            }

            buffer = (buffer << 5) | value;
            bitsLeft += 5;

            if (bitsLeft >= 8)
            {
                bitsLeft -= 8;
                output.Add((byte)((buffer >> bitsLeft) & 0xFF));
            }
        }

        return output.ToArray();
    }
}
