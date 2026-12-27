using System;
using Volo.Abp.Domain.Entities.Auditing;

namespace Admin.Jobs;

/// <summary>
/// 任务执行日志：一次触发对应一行，由 JobExecutionLogListener 在作业执行前后写入 / 更新。
/// 通过 JobConfigId 外键关联配置表，任务删除时日志随之级联删除。
/// </summary>
public class JobLog : CreationAuditedEntity<Guid>
{
    /// <summary>对应 JobConfig.Id，日志查询与清空都按它归属。</summary>
    public Guid JobConfigId { get; set; }

    /// <summary>Quartz 每次触发的唯一标识，开始与结束通过它关联同一行日志。</summary>
    public string FireInstanceId { get; set; } = string.Empty;

    public JobLogStatus Status { get; set; } = JobLogStatus.Running;

    /// <summary>开始执行时间（UTC）。</summary>
    public DateTime StartTime { get; set; }

    public DateTime? EndTime { get; set; }

    /// <summary>执行耗时（毫秒），结束时由调度器给出的实际耗时填充。</summary>
    public long DurationMs { get; set; }

    /// <summary>失败时的异常信息，成功时为空。</summary>
    public string? ErrorMessage { get; set; }

    protected JobLog()
    {
    }

    public JobLog(Guid id, Guid jobConfigId, string fireInstanceId, DateTime startTime)
        : base(id)
    {
        JobConfigId = jobConfigId;
        FireInstanceId = fireInstanceId;
        StartTime = startTime;
    }
}
