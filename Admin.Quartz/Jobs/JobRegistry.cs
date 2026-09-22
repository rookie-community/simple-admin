using Quartz;

namespace Admin.Jobs
{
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

        /// <summary>实现 <see cref="IJob"/> 的类型，Quartz 通过 ABP 的作业工厂从容器解析。</summary>
        public Type Type { get; }

        public string DisplayName { get; }

        public string Description { get; }

        /// <summary>新增任务时预填的 Cron 表达式。</summary>
        public string DefaultCron { get; }

        public string TypeName => Type.FullName ?? Type.Name;
    }

    /// <summary>
    /// 作业类型注册表：只有登记在这里的类型才会出现在「定时任务 - 新增」的作业类型下拉框中。
    /// 新增自定义作业时，除了实现 <see cref="IJob"/> 并注册到依赖注入容器，还要在此登记。
    /// </summary>
    public static class JobRegistry
    {
        public static IReadOnlyList<JobTypeDescriptor> All { get; } = new List<JobTypeDescriptor>
        {
            new(
                typeof(SampleJob),
                "示例任务",
                "按调度周期写一条带 JobKey 的执行日志，用于验证调度是否生效",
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

        /// <summary>按类型全名或短名查找，找不到返回 null。</summary>
        public static JobTypeDescriptor? Find(string? typeName)
        {
            if (string.IsNullOrWhiteSpace(typeName))
            {
                return null;
            }

            return All.FirstOrDefault(x =>
                string.Equals(x.TypeName, typeName, StringComparison.Ordinal)
                || string.Equals(x.Type.Name, typeName, StringComparison.Ordinal));
        }

        public static string GetDisplayName(Type? type)
        {
            if (type is null)
            {
                return string.Empty;
            }

            return All.FirstOrDefault(x => x.Type == type)?.DisplayName ?? type.Name;
        }
    }
}
