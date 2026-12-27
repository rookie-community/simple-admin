using System;
using Volo.Abp.Domain.Entities.Auditing;

namespace Admin.Jobs;

/// <summary>
/// 定时任务配置：每条记录对应调度器里的一个 Job 与其 Cron Trigger。
/// 程序启动时按本表把启用的任务注册进 Quartz，运行期的新增 / 修改 / 删除也以本表为准同步调度器。
/// </summary>
public class JobConfig : CreationAuditedEntity<Guid>
{
    /// <summary>任务名称（Quartz JobKey 名称，全局唯一，创建后不可修改）。</summary>
    public string JobName { get; set; } = string.Empty;

    /// <summary>界面展示名称。</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>任务分组（Quartz JobKey / TriggerKey 分组），默认 Default。</summary>
    public string JobGroup { get; set; } = "Default";

    /// <summary>作业实现类的完整类型名（仅允许 Admin.Quartz 程序集内的 IJob 实现）。</summary>
    public string JobType { get; set; } = string.Empty;

    /// <summary>Quartz 格式的 Cron 表达式，如「0 * * ? * *」表示每分钟执行一次。</summary>
    public string CronExpression { get; set; } = string.Empty;

    public string? Description { get; set; }

    /// <summary>停用后配置保留，但从调度器中移除，不再触发。</summary>
    public bool IsEnabled { get; set; } = true;

    protected JobConfig()
    {
    }

    public JobConfig(Guid id, string jobName, string displayName, string jobType, string cronExpression)
        : base(id)
    {
        JobName = jobName;
        DisplayName = displayName;
        JobType = jobType;
        CronExpression = cronExpression;
    }
}
