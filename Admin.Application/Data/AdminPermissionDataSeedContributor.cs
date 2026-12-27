using System.Threading.Tasks;
using Admin.Permissions;
using Volo.Abp.Data;
using Volo.Abp.DependencyInjection;
using Volo.Abp.MultiTenancy;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Uow;

namespace Admin.Data;

/// <summary>
/// 平台自定义权限基础数据（仅宿主）：确保内置 admin 角色拥有 Admin 分组下的全部权限
/// （任务调度、审计日志、安全日志、声明类型、后台作业队列、组织架构及其按钮权限）。
/// 新建库时 ABP 的 <see cref="PermissionDataSeedContributor"/> 已按「全部已启用权限」授予 admin，
/// 这里是幂等兜底，让已存在的宿主库在升级后无需手工逐项勾选即可使用新增页面。
///
/// 租户侧直接跳过：租户 admin 角色的权限同样由 ABP 内置播种按「全部已启用权限」授予
/// （DbMigrator 会逐个租户执行种植），显式授权只会在内置播种之前抢先写入，
/// 与内置播种重复触发 AbpPermissionGrants 唯一索引冲突（与 AdminTenantAdminRolePermissionDataSeedContributor 同一结论）。
/// </summary>
public class AdminPermissionDataSeedContributor : IDataSeedContributor, ITransientDependency
{
    private const string AdminRoleName = "admin";

    /// <summary>Admin 权限分组下平台定义的全部权限（须与 AdminPermissionDefinitionProvider 保持一致）。</summary>
    private static readonly string[] AdminGroupPermissions =
    {
        AdminPermissions.Scheduler,
        AdminPermissions.SchedulerActions.Create,
        AdminPermissions.SchedulerActions.Update,
        AdminPermissions.SchedulerActions.Delete,
        AdminPermissions.SchedulerActions.Toggle,
        AdminPermissions.SchedulerActions.RunOnce,
        AdminPermissions.SchedulerActions.ViewLogs,
        AdminPermissions.SchedulerActions.ClearLogs,

        AdminPermissions.AuditLogs,
        AdminPermissions.SecurityLogs,

        AdminPermissions.ClaimTypes,
        AdminPermissions.ClaimTypeActions.Create,
        AdminPermissions.ClaimTypeActions.Update,
        AdminPermissions.ClaimTypeActions.Delete,

        AdminPermissions.BackgroundJobs,
        AdminPermissions.BackgroundJobActions.Retry,
        AdminPermissions.BackgroundJobActions.Delete,

        AdminPermissions.OrganizationUnits,
        AdminPermissions.OrganizationUnitActions.Create,
        AdminPermissions.OrganizationUnitActions.Update,
        AdminPermissions.OrganizationUnitActions.Delete,
        AdminPermissions.OrganizationUnitActions.ManageMembers
    };

    private readonly IPermissionManager _permissionManager;
    private readonly ICurrentTenant _currentTenant;

    public AdminPermissionDataSeedContributor(
        IPermissionManager permissionManager,
        ICurrentTenant currentTenant)
    {
        _permissionManager = permissionManager;
        _currentTenant = currentTenant;
    }

    [UnitOfWork]
    public virtual async Task SeedAsync(DataSeedContext context)
    {
        // 租户侧由 ABP 内置播种统一按全部已启用权限授予租户 admin 角色，这里不重复写入
        var tenantId = context.TenantId ?? _currentTenant.Id;
        if (tenantId != null)
        {
            return;
        }

        foreach (var permissionName in AdminGroupPermissions)
        {
            var permission = await _permissionManager.GetForRoleAsync(AdminRoleName, permissionName);

            if (!permission.IsGranted)
            {
                await _permissionManager.SetForRoleAsync(AdminRoleName, permissionName, true);
            }
        }
    }
}
