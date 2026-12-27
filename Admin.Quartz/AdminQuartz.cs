using System.Reflection;
using Quartz;
using Volo.Abp;

namespace Admin.Jobs;

/// <summary>一个可被后台调度管理的作业类型。</summary>
public sealed class JobTypeDescriptor
{
    public JobTypeDescriptor(Type type, string displayName, string description, string defaultCron)
    {
        Type = type;
        DisplayName = displayName;
        Description = description;
        DefaultCron = defaultCron;
    }

    /// <summary>实现 <see cref="IJob"/> 的类型，Quartz 通过容器解析实例。</summary>
    public Type Type { get; }

    public string DisplayName { get; }

    public string Description { get; }

    /// <summary>新增任务时预填的 Cron 表达式。</summary>
    public string DefaultCron { get; }

    public string TypeName => Type.FullName ?? Type.Name;
}

/// <summary>
/// Quartz 调度集中注册入口：提供配置表可选的作业类型清单与调度常量。
/// 任务不写死在调度器里，统一维护在 AppJobConfigs 配置表中，启动时由 AdminQuartzModule 调用 SyncAllAsync 注册。
/// </summary>
public static class AdminQuartz
{
    /// <summary>配置表 JobGroup 的默认值。</summary>
    public const string DefaultJobGroup = "Default";

    /// <summary>JobDataMap 中存放任务配置主键的键名，执行日志按它关联配置表。</summary>
    public const string JobConfigIdKey = "JobConfigId";

    private static readonly Assembly QuartzAssembly = typeof(AdminQuartz).Assembly;

    /// <summary>作业类型内置元数据（展示名、说明、默认 Cron），对应 Admin.Jobs 命名空间下的作业实现。</summary>
    public static IReadOnlyList<JobTypeDescriptor> All { get; } = new List<JobTypeDescriptor>
    {
        new(
            typeof(SampleJob),
            "示例任务",
            "按调度周期写一条执行日志，用于验证调度是否生效",
            "0/30 * * * * ?"),

        new(
            typeof(HeartbeatJob),
            "心跳任务",
            "周期性记录服务心跳日志",
            "0 0/5 * * * ?"),

        new(
            typeof(AuditLogCleanupJob),
            "审计日志清理",
            "按 AuditLog:RetentionDays 配置分批删除过期的审计日志（子表随外键级联删除）",
            "0 0 3 * * ?")
    };

    /// <summary>
    /// 可配置的作业类型：只放行 Admin.Quartz 程序集内、Admin.Jobs 命名空间下、非抽象且实现了 IJob 的类。
    /// 配置表里保存完整类型名，解析与校验都以这里为准，避免通过配置反射到任意类型。
    /// </summary>
    public static IReadOnlyList<Type> GetJobTypes() =>
        QuartzAssembly.GetTypes()
            .Where(x => !x.IsAbstract
                && !x.IsInterface
                && typeof(IJob).IsAssignableFrom(x)
                && !string.IsNullOrEmpty(x.Namespace)
                && (x.Namespace == "Admin.Jobs" || x.Namespace.StartsWith("Admin.Jobs.", StringComparison.Ordinal)))
            .OrderBy(x => x.Name, StringComparer.Ordinal)
            .ToList();

    /// <summary>按类型全名解析作业实现，找不到返回 null。</summary>
    public static Type? ResolveJobType(string? typeName)
    {
        if (string.IsNullOrWhiteSpace(typeName))
        {
            return null;
        }

        return GetJobTypes().FirstOrDefault(x => string.Equals(x.FullName, typeName, StringComparison.Ordinal));
    }

    public static Type ResolveJobTypeRequired(string? typeName) =>
        ResolveJobType(typeName) ?? throw new UserFriendlyException($"不支持的作业类型：{typeName}");

    public static JobTypeDescriptor? FindDescriptor(Type? type) =>
        type is null ? null : All.FirstOrDefault(x => x.Type == type);

    public static JobTypeDescriptor? FindDescriptor(string? typeName) =>
        All.FirstOrDefault(x => string.Equals(x.TypeName, typeName, StringComparison.Ordinal));

    public static string GetDisplayName(Type? type) =>
        FindDescriptor(type)?.DisplayName ?? type?.Name ?? string.Empty;

    public static string GetDescription(string? typeName) =>
        FindDescriptor(typeName)?.Description ?? string.Empty;

    public static string GetDefaultCron(string? typeName) =>
        FindDescriptor(typeName)?.DefaultCron ?? string.Empty;
}
