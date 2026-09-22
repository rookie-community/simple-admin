using System.Linq;
using Admin.Localization;
using Volo.Abp.Features;
using Volo.Abp.Localization;
using Volo.Abp.SettingManagement;
using Volo.Abp.Validation.StringValues;

namespace Admin.Features;

/// <summary>
/// Admin 业务 Feature 定义（集中定义入口，US-D1）。
///
/// 1. <see cref="AdminFeatures.EnableChatConsole"/>：演示 Feature，bool 开关、默认 false、
///    isVisibleToClients=true（经 /api/abp/application-configuration 下发）。
/// 2. 关于 <c>SettingManagement.AllowChangingEmailSettings</c>：
///    ABP 把 <c>AllowChangingEmailSettingsFeatureSimpleStateChecker</c> 挂在
///    <c>SettingManagement.Emailing</c> 权限上——宿主侧（ICurrentTenant 不可用）直接放行；
///    租户侧必须该 Feature 为 true，权限才 IsEnabled，否则不但 403，连授权写入都会被拒
///    （PermissionManager.SetAsync 抛 "The permission ... is disabled!"）。
///    该 Feature 由框架 <c>SettingManagementFeatureDefinitionProvider</c>（Volo.Abp.SettingManagement.Domain.Shared）
///    定义为 <c>SettingManagement.Enable</c> 的子 Feature，默认 "false"，因此本项目<b>不重复定义</b>
///    （重复会抛 Duplicate feature name），改由
///    <c>AdminTenantAdminRolePermissionDataSeedContributor</c> 在新建租户时写入租户级值 "true"。
/// </summary>
public class AdminFeatureDefinitionProvider : FeatureDefinitionProvider
{
    public override void Define(IFeatureDefinitionContext context)
    {
        var group = context.AddGroup(
            AdminFeatures.GroupName,
            displayName: LocalizableString.Create<AdminResource>("FeatureGroup:Admin"));

        group.AddFeature(
            AdminFeatures.EnableChatConsole,
            defaultValue: "false",
            displayName: LocalizableString.Create<AdminResource>("Feature:Admin.EnableChatConsole"),
            description: LocalizableString.Create<AdminResource>("Feature:Admin.EnableChatConsole.Description"),
            valueType: new ToggleStringValueType(),
            isVisibleToClients: true);

        // 说明：SettingManagement.AllowChangingEmailSettings 已由框架侧 Provider 定义（重复 AddFeature
        // 会抛 "Duplicate feature name"），本项目不重复定义；租户侧需要开启它时，由
        // AdminTenantAdminRolePermissionDataSeedContributor 在新建租户时写入租户级 Feature 值。
    }
}
