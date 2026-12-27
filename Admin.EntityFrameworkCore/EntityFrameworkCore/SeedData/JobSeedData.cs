using System;
using Admin.Jobs;

namespace Admin.EntityFrameworkCore.SeedData;

/// <summary>
/// 任务调度种子数据：内置示例任务配置（仅在建库 / 迁移时写入一次）。
/// JobType 保存完整类型名，须对应 Admin.Quartz 程序集内实现 IJob 的类（见 AdminQuartz）。
/// </summary>
public static class JobSeedData
{
    public static JobConfig[] JobConfigs { get; } =
    {
        new(
            Guid.Parse("b1f4c6a2-7d31-4c58-9e2a-6f0d81c3e001"),
            "sample-job",
            "示例任务",
            "Admin.Jobs.SampleJob",
            "0/30 * * * * ?")
        {
            JobGroup = "Default",
            Description = "示例任务：每 30 秒执行一次，写入一条执行日志",
            IsEnabled = true
        },
        new(
            Guid.Parse("b1f4c6a2-7d31-4c58-9e2a-6f0d81c3e002"),
            "heartbeat-job",
            "心跳任务",
            "Admin.Jobs.HeartbeatJob",
            "0 0/5 * * * ?")
        {
            JobGroup = "Default",
            Description = "心跳任务：每 5 分钟记录一次服务心跳日志",
            IsEnabled = true
        },
        new(
            Guid.Parse("b1f4c6a2-7d31-4c58-9e2a-6f0d81c3e003"),
            "audit-log-cleanup-job",
            "审计日志清理",
            "Admin.Jobs.AuditLogCleanupJob",
            "0 0 3 * * ?")
        {
            JobGroup = "Default",
            Description = "审计日志清理：每天凌晨 3 点按 AuditLog:RetentionDays 配置分批删除过期审计日志",
            IsEnabled = true
        }
    };
}
