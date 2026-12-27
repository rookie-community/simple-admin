using Admin.Commons;
using Admin.Desktop.Resources.Langs;
using Admin.Desktop.View;
using Admin.Desktop.View.AuditLogs;
using Admin.Desktop.View.Identity.BackgroundJobs;
using Admin.Desktop.View.Identity.ClaimTypes;
using Admin.Desktop.View.Identity.OrganizationUnits;
using Admin.Desktop.View.Identity.SecurityLogs;
using Admin.Desktop.View.Permissions;
using Admin.Desktop.View.Quartz;
using Admin.Desktop.View.Reports;
using Admin.Desktop.View.SettingManagement.EmailSettings;
using Admin.Desktop.View.Tenants;
using Admin.Desktop.View.Users;
using Admin.Permissions;
using Volo.Abp.FeatureManagement;
using Volo.Abp.Identity;
using Volo.Abp.SettingManagement;
using Volo.Abp.TenantManagement;

namespace Admin.Desktop.Tools
{
    public static class NavProvider
    {
        public static IReadOnlyList<NavDto> GetNavConfigs()
        {
            var menus = new List<NavDto>
            {
                GetWorkbenchItem(),
                GetSystemGroup(),
                GetAuditLogGroup(),
                GetSchedulerGroup(),
                GetReportGroup(),
                GetAbourGroup()
            };
            return menus;
        }

        /// <summary>工作台（外层叶子菜单，直接打开控制台 ConsoleView）。</summary>
        private static NavDto GetWorkbenchItem()
        {
            return new NavDto
            {
                Icon = "\xf015",
                Name = "工作台",
                Type = NavType.UserControl,
                Content = typeof(ConsoleView).FullName,
            };
        }

        /// <summary>系统管理（对齐 Web 端 System 分组，顺序与条目同 Web：用户/角色/组织架构/声明类型/租户/设置/功能管理）。</summary>
        private static NavDto GetSystemGroup()
        {
            return new NavDto
            {
                Icon = "\xf0ad",
                Name = "系统管理",
                Type = NavType.Group,
                PermissionName = string.Empty,
                Items = new List<NavDto>
                {
                    new NavDto
                    {
                        Icon = "\xf007",
                        Name = "用户管理",
                        Type = NavType.UserControl,
                        PermissionName = IdentityPermissions.Users.Default,
                        Content = typeof(UserView).FullName,
                    },
                    new NavDto
                    {
                        Icon = "\xf2b9",
                        Name = "角色管理",
                        Type = NavType.UserControl,
                        PermissionName = IdentityPermissions.Roles.Default,
                        Content = typeof(RoleView).FullName,
                    },
                    new NavDto
                    {
                        Icon = "\xe4d5",
                        Name = "组织架构",
                        Type = NavType.UserControl,
                        PermissionName = AdminPermissions.OrganizationUnits,
                        Content = typeof(OrganizationUnitView).FullName,
                    },
                    new NavDto
                    {
                        Icon = "\xf0cb",
                        Name = "声明类型",
                        Type = NavType.UserControl,
                        PermissionName = AdminPermissions.ClaimTypes,
                        Content = typeof(ClaimTypeView).FullName,
                    },
                    new NavDto
                    {
                        Icon = "\xe4da",
                        Name = "租户管理",
                        Type = NavType.UserControl,
                        PermissionName = TenantManagementPermissions.Tenants.Default,
                        Content = typeof(TenantView).FullName,
                    },
                    new NavDto
                    {
                        Icon = "\xf013",
                        Name = "设置管理",
                        Type = NavType.UserControl,
                        PermissionName = SettingManagementPermissions.Emailing,
                        Content = typeof(EmailSettingView).FullName,
                    },
                    new NavDto
                    {
                        Icon = "\xf1b3",
                        Name = "功能管理",
                        Type = NavType.UserControl,
                        PermissionName = FeatureManagementPermissions.ManageHostFeatures,
                        Content = typeof(FeatureManagementView).FullName,
                    },
                }
            };
        }

        /// <summary>日志审计（对齐 Web 端 Logs 分组）。</summary>
        private static NavDto GetAuditLogGroup()
        {
            return new NavDto
            {
                Icon = "\xf46d",
                Name = "日志审计",
                Type = NavType.Group,
                Items = new List<NavDto>
                {
                    new NavDto
                    {
                        Icon = "\xf46d",
                        Name = "审计日志",
                        Type = NavType.UserControl,
                        PermissionName = AdminPermissions.AuditLogs,
                        Content = typeof(AuditLogView).FullName
                    },
                    new NavDto
                    {
                        Icon = "\xf132",
                        Name = "安全日志",
                        Type = NavType.UserControl,
                        PermissionName = AdminPermissions.SecurityLogs,
                        Content = typeof(SecurityLogsView).FullName
                    }
                }
            };
        }

        /// <summary>任务调度（对齐 Web 端 Jobs 分组：定时任务 + 作业队列）。</summary>
        private static NavDto GetSchedulerGroup()
        {
            return new NavDto
            {
                Icon = "\xf150",
                Name = "任务调度",
                Type = NavType.Group,
                PermissionName = string.Empty,
                Items = new List<NavDto>
                {
                    new NavDto
                    {
                        Icon = "\xf017",
                        Name = "定时任务",
                        Type = NavType.UserControl,
                        PermissionName = AdminPermissions.Scheduler,
                        Content = typeof(QuartzView).FullName,
                    },
                    new NavDto
                    {
                        Icon = "\xf021",
                        Name = "作业队列",
                        Type = NavType.UserControl,
                        PermissionName = AdminPermissions.BackgroundJobs,
                        Content = typeof(BackgroundJobView).FullName,
                    },
                }
            };
        }

        private static NavDto GetReportGroup()
        {
            return new NavDto
            {
                Icon = "\xf201",
                Name = "报表设计",
                Type = NavType.UserControl,
                Content = typeof(ReportDesign).FullName,
            };
        }

        private static NavDto GetAbourGroup()
        {
            return new NavDto
            {
                Icon = "\xf05a",
                Name = "关于",
                LangKey = LangKeys.About,
                Type = NavType.Web,
                Content = "https://gitee.com/tzm2270969436",
            };
        }
    }
}
