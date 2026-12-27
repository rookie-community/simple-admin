namespace Admin.Permissions;

/// <summary>
/// 平台自有功能（菜单 + 按钮）的权限编码。
/// 用户 / 角色 / 租户 / 设置 / 功能管理等页面继续复用 ABP 内置权限（AbpIdentity.* / AbpTenantManagement.* 等），
/// 这里只定义 ABP 社区版没有内置权限定义的页面：任务调度、审计日志、安全日志、声明类型、后台作业队列、组织架构。
/// 每个顶级权限控制页面与列表查看，子权限控制页面内的写操作（与 AdminPermissionDefinitionProvider 一一对应）。
/// </summary>
public static class AdminPermissions
{
    public const string GroupName = "Admin";

    /// <summary>
    /// 任务调度（自建页面，替代 Quartz 官方 Dashboard）：菜单权限控制页面与列表查看，
    /// 增删改、启停、立即执行、查看 / 清空日志各自独立授权。
    /// </summary>
    public const string Scheduler = "Settings.System.Scheduler";

    /// <summary>任务调度页面的按钮权限。</summary>
    public static class SchedulerActions
    {
        public const string Create = Scheduler + ".Create";

        public const string Update = Scheduler + ".Update";

        public const string Delete = Scheduler + ".Delete";

        /// <summary>批量启动 / 批量暂停共用一个权限：两者都会改变调度器里的任务状态。</summary>
        public const string Toggle = Scheduler + ".Toggle";

        public const string RunOnce = Scheduler + ".RunOnce";

        public const string ViewLogs = Scheduler + ".ViewLogs";

        public const string ClearLogs = Scheduler + ".ClearLogs";
    }

    /// <summary>审计日志（查看列表与详情）。</summary>
    public const string AuditLogs = "Admin.AuditLogs";

    /// <summary>安全日志（查看登录 / 注销等安全事件）。</summary>
    public const string SecurityLogs = "Admin.SecurityLogs";

    /// <summary>声明类型管理（ABP 社区版没有内置权限定义，由平台自定义）。</summary>
    public const string ClaimTypes = "Admin.ClaimTypes";

    /// <summary>声明类型页面的按钮权限。</summary>
    public static class ClaimTypeActions
    {
        public const string Create = ClaimTypes + ".Create";

        public const string Update = ClaimTypes + ".Update";

        public const string Delete = ClaimTypes + ".Delete";
    }

    /// <summary>后台作业队列管理（AbpBackgroundJobs 表的队列查看 / 重试 / 删除）。</summary>
    public const string BackgroundJobs = "Admin.BackgroundJobs";

    /// <summary>后台作业队列页面的按钮权限。</summary>
    public static class BackgroundJobActions
    {
        public const string Retry = BackgroundJobs + ".Retry";

        public const string Delete = BackgroundJobs + ".Delete";
    }

    /// <summary>组织架构（机构树维护与成员 / 角色分配）。</summary>
    public const string OrganizationUnits = "Admin.OrganizationUnits";

    /// <summary>组织架构页面的按钮权限。</summary>
    public static class OrganizationUnitActions
    {
        public const string Create = OrganizationUnits + ".Create";

        public const string Update = OrganizationUnits + ".Update";

        public const string Delete = OrganizationUnits + ".Delete";

        /// <summary>向机构添加 / 移除成员与角色。</summary>
        public const string ManageMembers = OrganizationUnits + ".ManageMembers";
    }
}
