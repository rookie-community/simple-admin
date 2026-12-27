using Admin.Localization;
using Admin.Permissions;
using Microsoft.Extensions.Localization;
using Volo.Abp.FeatureManagement;
using Volo.Abp.Identity;
using Volo.Abp.SettingManagement;
using Volo.Abp.TenantManagement;
using Volo.Abp.UI.Navigation;

namespace Admin.Web.Menus;

/// 左侧菜单（工作台/系统管理/日志审计/任务调度），驱动 layui 侧边栏渲染。
/// layui 仅支持「分组 + 叶子」两级结构。
public class AdminMainMenuContributor : IMenuContributor
{
    public virtual Task ConfigureMenuAsync(MenuConfigurationContext context)
    {
        if (context.Menu.Name != StandardMenus.Main)
        {
            return Task.CompletedTask;
        }

        ConfigureMainMenu(context);
        return Task.CompletedTask;
    }

    private void ConfigureMainMenu(MenuConfigurationContext context)
    {
        var localizer = context.ServiceProvider.GetRequiredService<IStringLocalizer<AdminResource>>();
        var menu = context.Menu;

        // 工作台
        menu.AddItem(
            new ApplicationMenuItem(
                "Workbench",
                localizer["Menu:Workbench"],
                icon: "layui-icon-home",
                order: 1)
            .AddItem(new ApplicationMenuItem(
                "Workbench.Console",
                localizer["Menu:Console"],
                url: "/Home/Console",
                icon: "layui-icon-dialogue",
                order: 1))
        );

        // 系统管理
        menu.AddItem(
            new ApplicationMenuItem(
                "System",
                localizer["Menu:System"],
                icon: "layui-icon-set",
                order: 2)
            .AddItem(new ApplicationMenuItem(
                    "System.Users",
                    localizer["Menu:Users"],
                    url: "/Admin/Users",
                    icon: "layui-icon-user",
                    order: 1,
                    requiredPermissionName: IdentityPermissions.Users.Default))
            .AddItem(new ApplicationMenuItem(
                    "System.Roles",
                    localizer["Menu:Roles"],
                    url: "/Admin/Roles",
                    icon: "layui-icon-auz",
                    order: 2,
                    requiredPermissionName: IdentityPermissions.Roles.Default))
            .AddItem(new ApplicationMenuItem(
                    "System.OrganizationUnits",
                    localizer["Menu:OrganizationUnits"],
                    url: "/Admin/OrganizationUnits",
                    icon: "layui-icon-group",
                    order: 3,
                    requiredPermissionName: AdminPermissions.OrganizationUnits))
            // 权限配置不再单独设菜单：角色管理 / 用户管理的行内「权限」按钮直接打开权限树
            .AddItem(new ApplicationMenuItem(
                    "System.ClaimTypes",
                    localizer["Menu:ClaimTypes"],
                    url: "/Admin/ClaimTypes",
                    icon: "layui-icon-tabs",
                    order: 4,
                    requiredPermissionName: AdminPermissions.ClaimTypes))
            .AddItem(new ApplicationMenuItem(
                    "System.Tenants",
                    localizer["Menu:Tenants"],
                    url: "/Admin/Tenants",
                    icon: "layui-icon-website",
                    order: 5,
                    requiredPermissionName: TenantManagementPermissions.Tenants.Default))
            // 设置管理（C-1：复用 SettingManagement.Emailing 权限显隐，零新增权限定义）
            .AddItem(new ApplicationMenuItem(
                    "System.Settings",
                    localizer["Menu:Settings"],
                    url: "/Admin/Settings",
                    icon: "layui-icon-set",
                    order: 6,
                    requiredPermissionName: SettingManagementPermissions.Emailing))
            // 功能管理（C-1：复用 FeatureManagement.ManageHostFeatures 权限显隐，零新增权限定义）
            .AddItem(new ApplicationMenuItem(
                    "System.Features",
                    localizer["Menu:Features"],
                    url: "/Admin/Features",
                    icon: "layui-icon-component",
                    order: 7,
                    requiredPermissionName: FeatureManagementPermissions.ManageHostFeatures))
        );

        // 日志审计
        menu.AddItem(
            new ApplicationMenuItem(
                "Logs",
                localizer["Menu:Logs"],
                icon: "layui-icon-log",
                order: 3)
            .AddItem(new ApplicationMenuItem(
                "Logs.AuditLogs",
                localizer["Menu:AuditLogs"],
                url: "/Admin/AuditLogs",
                icon: "layui-icon-log",
                order: 1,
                requiredPermissionName: AdminPermissions.AuditLogs))
            // 安全日志（Identity 登录/注销等安全事件；平台自定义权限）
            .AddItem(new ApplicationMenuItem(
                "Logs.SecurityLogs",
                localizer["Menu:SecurityLogs"],
                url: "/Admin/SecurityLogs",
                icon: "layui-icon-vercode",
                order: 2,
                requiredPermissionName: AdminPermissions.SecurityLogs))
        );

        // 任务调度
        menu.AddItem(
            new ApplicationMenuItem(
                "Jobs",
                localizer["Menu:Jobs"],
                icon: "layui-icon-time",
                order: 4)
            .AddItem(new ApplicationMenuItem(
                "Jobs.ScheduledJobs",
                localizer["Menu:ScheduledJobs"],
                url: "/Admin/Jobs",
                icon: "layui-icon-time",
                order: 1,
                requiredPermissionName: AdminPermissions.Scheduler))
            // 作业队列（AbpBackgroundJobs 表的队列管理；平台自定义权限）
            .AddItem(new ApplicationMenuItem(
                "Jobs.BackgroundJobs",
                localizer["Menu:BackgroundJobs"],
                url: "/Admin/BackgroundJobs",
                icon: "layui-icon-refresh",
                order: 2,
                requiredPermissionName: AdminPermissions.BackgroundJobs))
        );
    }
}
