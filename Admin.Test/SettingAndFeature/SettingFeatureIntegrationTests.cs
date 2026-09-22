using System.Linq;
using System.Threading.Tasks;
using Admin.Features;
using Admin.Permissions;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Emailing;
using Volo.Abp.FeatureManagement;
using Volo.Abp.Features;
using Volo.Abp.PermissionManagement;
using Volo.Abp.SettingManagement;
using Volo.Abp.Settings;
using Volo.Abp.TenantManagement;

namespace Admin.Test.SettingAndFeature;

/// <summary>
/// 第二期（设置管理 + 功能管理）集成测试：
///  - FR-2.1：ABP 内建 9 项邮件设置定义全部可解析，SmtpPassword 属性补齐（IsEncrypted=true / 不可见客户端）；
///  - FR-2.2：SmtpPassword 设置值加密落库（库内原始值≠明文），ISettingProvider 读回明文一致；
///  - FR-2.6：Admin.EnableChatConsole Feature 定义存在、默认 false、对客户端可见；
///  - FR-2.5：21 项权限冻结断言（在 BaselineSmokeTests 中已有，本类不重复断言、不改变授权集合）。
///
/// 全部断言基于每进程唯一的测试库（AdminTestBase），可重复执行。
/// </summary>
[TestClass]
public class SettingFeatureIntegrationTests : AdminTestBase
{
    private readonly ISettingDefinitionManager _settingDefinitionManager;
    private readonly IFeatureDefinitionManager _featureDefinitionManager;
    private readonly ISettingManager _settingManager;
    private readonly ISettingProvider _settingProvider;
    private readonly ISettingRepository _settingRepository;
    private readonly IFeatureChecker _featureChecker;
    private readonly IPermissionAppService _permissionAppService;

    public SettingFeatureIntegrationTests()
    {
        _settingDefinitionManager = GetRequiredService<ISettingDefinitionManager>();
        _featureDefinitionManager = GetRequiredService<IFeatureDefinitionManager>();
        _settingManager = GetRequiredService<ISettingManager>();
        _settingProvider = GetRequiredService<ISettingProvider>();
        _settingRepository = GetRequiredService<ISettingRepository>();
        _featureChecker = GetRequiredService<IFeatureChecker>();
        _permissionAppService = GetRequiredService<IPermissionAppService>();
    }

    /// <summary>9 项内建邮件设置定义全部可解析（FR-2.1 验收 ①④）。</summary>
    [TestMethod]
    public async Task Email_Settings_All_Nine_Definitions_Should_Be_Resolvable()
    {
        var names = new[]
        {
            EmailSettingNames.DefaultFromAddress,
            EmailSettingNames.DefaultFromDisplayName,
            EmailSettingNames.Smtp.Host,
            EmailSettingNames.Smtp.Port,
            EmailSettingNames.Smtp.UserName,
            EmailSettingNames.Smtp.Password,
            EmailSettingNames.Smtp.Domain,
            EmailSettingNames.Smtp.EnableSsl,
            EmailSettingNames.Smtp.UseDefaultCredentials
        };

        foreach (var name in names)
        {
            var definition = await _settingDefinitionManager.GetAsync(name);
            Assert.IsNotNull(definition, $"邮件设置定义 '{name}' 应可解析（禁止同名重复定义导致抛异常）。");
        }
    }

    /// <summary>SmtpPassword 属性补齐生效：IsEncrypted=true 且不下发客户端（D4）。</summary>
    [TestMethod]
    public async Task SmtpPassword_Definition_Should_Be_Encrypted_And_Hidden_From_Clients()
    {
        var definition = await _settingDefinitionManager.GetAsync(EmailSettingNames.Smtp.Password);

        Assert.IsNotNull(definition, "SmtpPassword 定义应存在。");
        Assert.IsTrue(definition.IsEncrypted, "SmtpPassword.IsEncrypted 应为 true（加密落库）。");
        Assert.IsFalse(definition.IsVisibleToClients, "SmtpPassword.IsVisibleToClients 应为 false（不下发客户端）。");
    }

    /// <summary>
    /// SmtpPassword 加密回读（FR-2.2 验收 ①②③）：
    /// 设置 → 库内原始值非明文 → ISettingProvider 读回明文一致。
    /// 测试结束清理写入的记录，保持库内状态确定。
    /// </summary>
    [TestMethod]
    public async Task SmtpPassword_Should_Be_Encrypted_At_Rest_And_Roundtrip_Plaintext()
    {
        const string plainTextPassword = "P@ssw0rd-加密回读-2026";

        // 1) 写入（全局 Provider：G）
        await _settingManager.SetGlobalAsync(EmailSettingNames.Smtp.Password, plainTextPassword);

        try
        {
            // 2) 库内原始值应已加密：非 null、非明文
            var rawSettings = await _settingRepository.GetListAsync(
                GlobalSettingValueProvider.ProviderName, null);

            var rawPasswordSetting = rawSettings.FirstOrDefault(s => s.Name == EmailSettingNames.Smtp.Password);

            Assert.IsNotNull(rawPasswordSetting, "AbpSettings 表中应存在 SmtpPassword 的 G 记录。");
            Assert.AreNotEqual(
                plainTextPassword,
                rawPasswordSetting.Value,
                "AbpSettings.Value 不应存明文密码（IsEncrypted 加密落库）。");

            // 3) 经设置体系读回应得到明文（解密正确）
            var readBack = await _settingProvider.GetOrNullAsync(EmailSettingNames.Smtp.Password);

            Assert.AreEqual(plainTextPassword, readBack, "ISettingProvider 读回的 SmtpPassword 应与写入明文一致。");
        }
        finally
        {
            // 清理：删除测试写入的记录（幂等，保证重复执行稳定）
            var stored = await _settingRepository.GetListAsync(
                GlobalSettingValueProvider.ProviderName, null);

            var created = stored.FirstOrDefault(s => s.Name == EmailSettingNames.Smtp.Password);

            if (created != null)
            {
                await _settingRepository.DeleteAsync(created);
            }
        }
    }

    /// <summary>
    /// Admin.EnableChatConsole Feature 定义（FR-2.6 验收 ①②）：
    /// 定义可解析、归属 Admin 分组、默认 false、对客户端可见（application-configuration 下发的前提）。
    /// </summary>
    [TestMethod]
    public async Task EnableChatConsole_Feature_Definition_Should_Exist_With_Default_False()
    {
        var feature = await _featureDefinitionManager.GetOrNullAsync(AdminFeatures.EnableChatConsole);

        Assert.IsNotNull(feature, $"Feature 定义 '{AdminFeatures.EnableChatConsole}' 应可解析。");
        Assert.AreEqual("false", feature.DefaultValue, "EnableChatConsole 默认值应为 false。");
        Assert.IsTrue(feature.IsVisibleToClients, "EnableChatConsole 应对客户端可见（isVisibleToClients=true）。");

        // 分组归属的正确口径：分组关系挂在 FeatureGroupDefinition.Features 上。
        // （FeatureDefinition.Parent 只表示「父 Feature」，用于 CreateChildFeature 的子功能场景，
        //   顶层 Feature 的 Parent 恒为 null，不能用它断言分组。）
        var groups = await _featureDefinitionManager.GetGroupsAsync();

        var group = groups.FirstOrDefault(g => g.Name == AdminFeatures.GroupName);

        Assert.IsNotNull(group, $"应存在 Feature 分组 '{AdminFeatures.GroupName}'。");
        Assert.IsTrue(
            group.Features.Any(f => f.Name == AdminFeatures.EnableChatConsole),
            $"'{AdminFeatures.EnableChatConsole}' 应归属 '{AdminFeatures.GroupName}' 分组。");
    }

    /// <summary>未授权时 Feature 值取默认 false（FR-2.6 验收 ② 的运行时口径）。</summary>
    [TestMethod]
    public async Task EnableChatConsole_Should_Be_Disabled_By_Default()
    {
        var enabled = await _featureChecker.IsEnabledAsync(AdminFeatures.EnableChatConsole);

        Assert.IsFalse(enabled, "未授权时 EnableChatConsole 应为默认 false。");
    }

    /// <summary>
    /// 权限基线复查（FR-2.5）：本类未新增任何权限定义的前提下，
    /// admin 的可见权限项总数仍为冻结基线 21（与 BaselineSmokeTests 同源口径的持续确认）。
    /// </summary>
    [TestMethod]
    public async Task Permission_Items_Total_Should_Still_Match_Frozen_Baseline()
    {
        var permissions = await _permissionAppService.GetAsync(PermissionProviders.Role, "admin");

        var totalCount = permissions.Groups.Sum(g => g.Permissions.Count);

        Assert.AreEqual(
            21,
            totalCount,
            $"本期未新增权限定义，可见权限项总数应仍为 21，实际为 {totalCount}。");
    }
}
