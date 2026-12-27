using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Quartz;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Uow;

namespace Admin.Jobs;

/// <summary>
/// 配置表到 Quartz 调度器的桥接：启动时全量同步，运行期按单条配置增删改与手动触发。
/// 调度器本身使用 RAMJobStore，配置表 AppJobConfigs 是唯一事实来源：每次启动都会按表重新注册启用中的任务。
/// </summary>
public class QuartzJobScheduler
{
    private readonly ISchedulerFactory _schedulerFactory;
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<QuartzJobScheduler> _logger;

    public QuartzJobScheduler(
        ISchedulerFactory schedulerFactory,
        IServiceScopeFactory scopeFactory,
        ILogger<QuartzJobScheduler> logger)
    {
        _schedulerFactory = schedulerFactory;
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    /// <summary>启动时调用：把配置表中启用的任务全部注册进调度器（同 Key 覆盖）。</summary>
    public virtual async Task SyncAllAsync(CancellationToken cancellationToken = default)
    {
        List<JobConfig> configs;

        // 启动阶段不在既有工作单元内，这里显式开一个独立工作单元读取配置表
        using (var scope = _scopeFactory.CreateScope())
        {
            var uowManager = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>();
            var repository = scope.ServiceProvider.GetRequiredService<IRepository<JobConfig, Guid>>();

            using var uow = uowManager.Begin(requiresNew: true, isTransactional: false);
            configs = await repository.GetListAsync(x => x.IsEnabled, cancellationToken: cancellationToken);
            await uow.CompleteAsync(cancellationToken);
        }

        foreach (var config in configs)
        {
            try
            {
                await ApplyAsync(config, cancellationToken);
            }
            catch (Exception ex)
            {
                // 单条配置有误不影响其他任务注册，错误写进日志便于排查
                _logger.LogError(ex, "注册定时任务 {JobName} 失败", config.JobName);
            }
        }
    }

    /// <summary>按当前配置注册或移除任务（启用则注册 / 覆盖，停用则移除）。</summary>
    public virtual async Task ApplyAsync(JobConfig config, CancellationToken cancellationToken = default)
    {
        if (!config.IsEnabled)
        {
            await RemoveAsync(config.JobName, config.JobGroup, cancellationToken);
            return;
        }

        var scheduler = await GetStartedSchedulerAsync(cancellationToken);
        var jobType = AdminQuartz.ResolveJobType(config.JobType)
            ?? throw new InvalidOperationException($"未找到作业类型 {config.JobType}");

        var jobKey = new JobKey(config.JobName, config.JobGroup);
        var triggerKey = new TriggerKey(GetTriggerName(config.JobName), config.JobGroup);
        var description = string.IsNullOrWhiteSpace(config.Description) ? config.DisplayName : config.Description;

        var jobDetail = JobBuilder.Create(jobType)
            .WithIdentity(jobKey)
            .WithDescription(description)
            .Build();

        // 把配置主键带进作业上下文，执行日志监听器据此关联配置表
        jobDetail.JobDataMap[AdminQuartz.JobConfigIdKey] = config.Id;

        var trigger = TriggerBuilder.Create()
            .WithIdentity(triggerKey)
            .WithDescription(description)
            .ForJob(jobKey)
            .WithCronSchedule(config.CronExpression)
            .Build();

        // RAMJobStore 下以「先删后建」实现同 Key 覆盖：Cron 变更、说明变更都直接生效
        if (await scheduler.CheckExists(jobKey, cancellationToken))
        {
            await scheduler.DeleteJob(jobKey, cancellationToken);
        }

        await scheduler.ScheduleJob(jobDetail, trigger, cancellationToken);
    }

    public virtual async Task RemoveAsync(string jobName, string jobGroup, CancellationToken cancellationToken = default)
    {
        var scheduler = await _schedulerFactory.GetScheduler(cancellationToken);
        var jobKey = new JobKey(jobName, jobGroup);

        if (await scheduler.CheckExists(jobKey, cancellationToken))
        {
            await scheduler.DeleteJob(jobKey, cancellationToken);
        }
    }

    /// <summary>立即触发一次（不影响原有 Cron 计划）。</summary>
    public virtual async Task RunOnceAsync(JobConfig config, CancellationToken cancellationToken = default)
    {
        var scheduler = await GetStartedSchedulerAsync(cancellationToken);
        var jobKey = new JobKey(config.JobName, config.JobGroup);

        if (!await scheduler.CheckExists(jobKey, cancellationToken))
        {
            throw new InvalidOperationException($"任务 {config.JobName} 尚未注册到调度器");
        }

        await scheduler.TriggerJob(jobKey, new JobDataMap(), cancellationToken);
    }

    /// <summary>下次触发时间（未注册或已停用时返回 null）。</summary>
    public virtual async Task<DateTimeOffset?> GetNextFireTimeAsync(
        string jobName,
        string jobGroup,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var scheduler = await _schedulerFactory.GetScheduler(cancellationToken);
            var trigger = await scheduler.GetTrigger(new TriggerKey(GetTriggerName(jobName), jobGroup), cancellationToken);

            return trigger?.GetNextFireTimeUtc();
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "读取任务 {JobName} 的下次执行时间失败", jobName);
            return null;
        }
    }

    private async Task<IScheduler> GetStartedSchedulerAsync(CancellationToken cancellationToken)
    {
        var scheduler = await _schedulerFactory.GetScheduler(cancellationToken);

        if (!scheduler.IsStarted)
        {
            await scheduler.Start(cancellationToken);
        }

        return scheduler;
    }

    private static string GetTriggerName(string jobName) => $"{jobName}-trigger";
}
