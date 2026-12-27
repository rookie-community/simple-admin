using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Volo.Abp.Account.Settings;
using Volo.Abp.Identity.Settings;
using Volo.Abp.SettingManagement;
using Volo.Abp.Settings;

namespace Admin.Test.SettingAndFeature;

/// <summary>
/// 安全策略设置集成测试（对齐 ABP Identity / Account 模块内建设置名）：
///  - 所有被「设置管理 → 安全策略」页读写的设置定义均可解析（没有重复定义异常）；
///  - 写入后 ISettingProvider 读回一致，且 AbpIdentityOptionsManager 动态生成的 IdentityOptions 立即生效；
///  - Account 开关（本地登录 / 自助注册）默认 true，可写可读；
///  - 测试结束清理写入记录，保证同一进程内可重复执行。
/// </summary>
[TestClass]
public class SecuritySettingIntegrationTests : AdminTestBase
{
    private readonly ISettingDefinitionManager _settingDefinitionManager;
    private readonly ISettingManager _settingManager;
    private readonly ISettingProvider _settingProvider;
    private readonly ISettingRepository _settingRepository;

    public SecuritySettingIntegrationTests()
    {
        _settingDefinitionManager = GetRequiredService<ISettingDefinitionManager>();
        _settingManager = GetRequiredService<ISettingManager>();
        _settingProvider = GetRequiredService<ISettingProvider>();
        _settingRepository = GetRequiredService<ISettingRepository>();
    }

    /// <summary>页面涉及的全部 Identity / Account 设置定义应可解析。</summary>
    [TestMethod]
    public async Task Security_Settings_Definitions_Should_All_Be_Resolvable()
    {
        var names = new[]
        {
            IdentitySettingNames.Password.RequiredLength,
            IdentitySettingNames.Password.RequiredUniqueChars,
            IdentitySettingNames.Password.RequireDigit,
            IdentitySettingNames.Password.RequireLowercase,
            IdentitySettingNames.Password.RequireUppercase,
            IdentitySettingNames.Password.RequireNonAlphanumeric,
            IdentitySettingNames.Lockout.AllowedForNewUsers,
            IdentitySettingNames.Lockout.LockoutDuration,
            IdentitySettingNames.Lockout.MaxFailedAccessAttempts,
            IdentitySettingNames.SignIn.RequireConfirmedEmail,
            IdentitySettingNames.SignIn.RequireConfirmedPhoneNumber,
            AccountSettingNames.EnableLocalLogin,
            AccountSettingNames.IsSelfRegistrationEnabled
        };

        foreach (var name in names)
        {
            var definition = await _settingDefinitionManager.GetOrNullAsync(name);
            Assert.IsNotNull(definition, $"设置定义 '{name}' 应可解析。");
        }
    }

    /// <summary>
    /// Identity 安全策略写入后应立即体现在 IdentityOptions 中：
    /// 密码策略、锁定策略、登录确认策略均由 AbpIdentityOptionsManager 动态读取设置。
    /// </summary>
    [TestMethod]
    public async Task Identity_Security_Settings_Should_Take_Effect_In_IdentityOptions()
    {
        var values = new Dictionary<string, string>
        {
            [IdentitySettingNames.Password.RequiredLength] = "10",
            [IdentitySettingNames.Password.RequiredUniqueChars] = "3",
            [IdentitySettingNames.Password.RequireDigit] = "true",
            [IdentitySettingNames.Password.RequireLowercase] = "false",
            [IdentitySettingNames.Password.RequireUppercase] = "true",
            [IdentitySettingNames.Password.RequireNonAlphanumeric] = "false",
            [IdentitySettingNames.Lockout.AllowedForNewUsers] = "false",
            [IdentitySettingNames.Lockout.LockoutDuration] = "600",
            [IdentitySettingNames.Lockout.MaxFailedAccessAttempts] = "3",
            [IdentitySettingNames.SignIn.RequireConfirmedEmail] = "true",
            [IdentitySettingNames.SignIn.RequireConfirmedPhoneNumber] = "true"
        };

        try
        {
            foreach (var pair in values)
            {
                await _settingManager.SetGlobalAsync(pair.Key, pair.Value);
            }

            // 与运行期一致：设置写入后调用动态选项管理器的 SetAsync 刷新缓存
            var identityOptionsAccessor = ServiceProvider.GetRequiredService<IOptions<IdentityOptions>>();
            await identityOptionsAccessor.SetAsync();
            var identityOptions = identityOptionsAccessor.Value;

            Assert.AreEqual(10, identityOptions.Password.RequiredLength, "RequiredLength 应生效。");
            Assert.AreEqual(3, identityOptions.Password.RequiredUniqueChars, "RequiredUniqueChars 应生效。");
            Assert.IsTrue(identityOptions.Password.RequireDigit, "RequireDigit 应生效。");
            Assert.IsFalse(identityOptions.Password.RequireLowercase, "RequireLowercase 应生效。");
            Assert.IsTrue(identityOptions.Password.RequireUppercase, "RequireUppercase 应生效。");
            Assert.IsFalse(identityOptions.Password.RequireNonAlphanumeric, "RequireNonAlphanumeric 应生效。");
            Assert.IsFalse(identityOptions.Lockout.AllowedForNewUsers, "AllowedForNewUsers 应生效。");
            Assert.AreEqual(
                TimeSpan.FromSeconds(600),
                identityOptions.Lockout.DefaultLockoutTimeSpan,
                "LockoutDuration 以秒为单位生效。");
            Assert.AreEqual(3, identityOptions.Lockout.MaxFailedAccessAttempts, "MaxFailedAccessAttempts 应生效。");
            Assert.IsTrue(identityOptions.SignIn.RequireConfirmedEmail, "RequireConfirmedEmail 应生效。");
            Assert.IsTrue(identityOptions.SignIn.RequireConfirmedPhoneNumber, "RequireConfirmedPhoneNumber 应生效。");
        }
        finally
        {
            await DeleteGlobalSettingsAsync(values.Keys);
        }
    }

    /// <summary>Account 本地登录 / 自助注册开关可写可读，默认值为 true。</summary>
    [TestMethod]
    public async Task Account_Login_And_Registration_Switches_Should_Be_Writable()
    {
        var names = new[]
        {
            AccountSettingNames.EnableLocalLogin,
            AccountSettingNames.IsSelfRegistrationEnabled
        };

        try
        {
            // 未显式配置时应回退到定义默认值 true
            foreach (var name in names)
            {
                Assert.AreEqual("true", await _settingProvider.GetOrNullAsync(name), $"'{name}' 默认值应为 true。");
            }

            await _settingManager.SetGlobalAsync(AccountSettingNames.EnableLocalLogin, "false");
            await _settingManager.SetGlobalAsync(AccountSettingNames.IsSelfRegistrationEnabled, "false");

            Assert.AreEqual("false", await _settingProvider.GetOrNullAsync(AccountSettingNames.EnableLocalLogin));
            Assert.AreEqual("false", await _settingProvider.GetOrNullAsync(AccountSettingNames.IsSelfRegistrationEnabled));
        }
        finally
        {
            await DeleteGlobalSettingsAsync(names);
        }
    }

    private async Task DeleteGlobalSettingsAsync(IEnumerable<string> names)
    {
        var nameSet = names.ToHashSet(StringComparer.Ordinal);

        var stored = await _settingRepository.GetListAsync(GlobalSettingValueProvider.ProviderName, null);

        foreach (var setting in stored.Where(x => nameSet.Contains(x.Name)).ToList())
        {
            await _settingRepository.DeleteAsync(setting);
        }
    }
}
