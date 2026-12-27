using System.Threading.Tasks;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.FeatureManagement;
using Volo.Abp.Features;
using Volo.Abp.MultiTenancy;
using Volo.Abp.SettingManagement;
using Volo.Abp.Uow;

namespace Admin.Data;

/// <summary>
/// 租户创建时开启租户级的「允许修改邮件设置」Feature。
///
/// 触发链（实测 ABP rel-10.6 源码确认）：<c>ITenantAppService.CreateAsync</c> 在
/// <c>CurrentTenant.Change(tenant.Id, tenant.Name)</c> 内调用
/// <c>IDataSeeder.SeedAsync(new DataSeedContext(tenant.Id))</c>，本贡献者随租户播种执行。
///
/// 为什么只需要开 Feature：
///  - ABP 把 <c>AllowChangingEmailSettingsFeatureSimpleStateChecker</c> 挂在
///    <c>SettingManagement.Emailing</c> 权限上；宿主侧（ICurrentTenant 不可用）直接放行，
///    租户侧该 Feature 必须为 true 权限才 IsEnabled；
///  - 框架 <c>SettingManagementFeatureDefinitionProvider</c> 把
///    <c>SettingManagement.AllowChangingEmailSettings</c> 定义为
///    <c>SettingManagement.Enable</c> 的子 Feature，默认 "false"、isAvailableToHost=false，
///    因此租户侧 Emailing 恒为 disabled → 设置管理 403（实测 QA 现象）；
///  - 租户 admin 角色的权限由 ABP 内置播种按「全部已启用权限」授予（宿主 29 / 租户 21 即此口径，
///    宿主 29 项含任务调度 8 项；租户可见权限集合不含仅宿主可见的租户管理类权限），
///    Feature 打开后 Emailing / Emailing.Test 随之进入已启用集合并被授予，
///    因此这里<b>不需要</b>再显式授权（显式授权反而会与内置播种重复插入，
///    触发 AbpPermissionGrants 唯一索引冲突）。
///
/// 权限基线（原 C-1 冻结已随任务调度需求调整）：宿主上下文（TenantId == null）直接返回；
/// 本贡献者不写宿主 admin 角色的授权（宿主 29 项基线由任务调度权限贡献者负责补齐）。
/// </summary>
public class AdminTenantAdminRolePermissionDataSeedContributor : IDataSeedContributor, ITransientDependency
{
    private readonly ICurrentTenant _currentTenant;
    private readonly IFeatureManager _featureManager;

    public AdminTenantAdminRolePermissionDataSeedContributor(
        ICurrentTenant currentTenant,
        IFeatureManager featureManager)
    {
        _currentTenant = currentTenant;
        _featureManager = featureManager;
    }

    [UnitOfWork]
    public virtual async Task SeedAsync(DataSeedContext context)
    {
        // 宿主播种不动：只改租户主体的 Feature 值
        var tenantId = context.TenantId ?? _currentTenant.Id;

        if (tenantId == null)
        {
            return;
        }

        await _featureManager.SetAsync(
            SettingManagementFeatures.AllowChangingEmailSettings,
            "true",
            TenantFeatureValueProvider.ProviderName,
            tenantId.Value.ToString());
    }
}
