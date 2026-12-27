using Admin.Localization;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.Localization;

namespace Admin.Permissions;

public class AdminPermissionDefinitionProvider : PermissionDefinitionProvider
{
    public override void Define(IPermissionDefinitionContext context)
    {
        var group = context.AddGroup(AdminPermissions.GroupName, L("Permission:Admin"));

        // 任务调度（菜单 + 按钮级权限，与 AdminPermissions 常量一致）
        var scheduler = group.AddPermission(AdminPermissions.Scheduler, L("Permission:Scheduler"));
        scheduler.AddChild(AdminPermissions.SchedulerActions.Create, L("Permission:Scheduler.Create"));
        scheduler.AddChild(AdminPermissions.SchedulerActions.Update, L("Permission:Scheduler.Update"));
        scheduler.AddChild(AdminPermissions.SchedulerActions.Delete, L("Permission:Scheduler.Delete"));
        scheduler.AddChild(AdminPermissions.SchedulerActions.Toggle, L("Permission:Scheduler.Toggle"));
        scheduler.AddChild(AdminPermissions.SchedulerActions.RunOnce, L("Permission:Scheduler.RunOnce"));
        scheduler.AddChild(AdminPermissions.SchedulerActions.ViewLogs, L("Permission:Scheduler.ViewLogs"));
        scheduler.AddChild(AdminPermissions.SchedulerActions.ClearLogs, L("Permission:Scheduler.ClearLogs"));

        // 审计日志 / 安全日志：只读页面，单权限控制查看
        group.AddPermission(AdminPermissions.AuditLogs, L("Permission:AuditLogs"));
        group.AddPermission(AdminPermissions.SecurityLogs, L("Permission:SecurityLogs"));

        // 声明类型（ABP 社区版未定义权限，平台自定义）
        var claimTypes = group.AddPermission(AdminPermissions.ClaimTypes, L("Permission:ClaimTypes"));
        claimTypes.AddChild(AdminPermissions.ClaimTypeActions.Create, L("Permission:ClaimTypes.Create"));
        claimTypes.AddChild(AdminPermissions.ClaimTypeActions.Update, L("Permission:ClaimTypes.Update"));
        claimTypes.AddChild(AdminPermissions.ClaimTypeActions.Delete, L("Permission:ClaimTypes.Delete"));

        // 后台作业队列
        var backgroundJobs = group.AddPermission(AdminPermissions.BackgroundJobs, L("Permission:BackgroundJobs"));
        backgroundJobs.AddChild(AdminPermissions.BackgroundJobActions.Retry, L("Permission:BackgroundJobs.Retry"));
        backgroundJobs.AddChild(AdminPermissions.BackgroundJobActions.Delete, L("Permission:BackgroundJobs.Delete"));

        // 组织架构（ABP 社区版未定义权限，平台自定义）
        var organizationUnits = group.AddPermission(AdminPermissions.OrganizationUnits, L("Permission:OrganizationUnits"));
        organizationUnits.AddChild(AdminPermissions.OrganizationUnitActions.Create, L("Permission:OrganizationUnits.Create"));
        organizationUnits.AddChild(AdminPermissions.OrganizationUnitActions.Update, L("Permission:OrganizationUnits.Update"));
        organizationUnits.AddChild(AdminPermissions.OrganizationUnitActions.Delete, L("Permission:OrganizationUnits.Delete"));
        organizationUnits.AddChild(AdminPermissions.OrganizationUnitActions.ManageMembers, L("Permission:OrganizationUnits.ManageMembers"));
    }

    private static LocalizableString L(string name)
    {
        return LocalizableString.Create<AdminResource>(name);
    }
}
