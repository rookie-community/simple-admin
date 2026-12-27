using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Quartz;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Uow;

namespace Admin.Jobs;

/// <summary>
/// 全局作业监听器：每次触发开始写一行 Running 日志，结束时按 FireInstanceId 回填耗时 / 终态 / 异常。
/// 只记录受 AppJobConfigs 配置表托管的作业（AppJobLogs.JobConfigId 有外键约束）；
/// ABP 自带 Quartz 后台工作者（如 TokenCleanupBackgroundWorker）和自动注册的 TestWorker 没有配置行，直接跳过。
/// 日志写入失败只记录到 ILogger，不能影响作业本身的执行与调度。
/// </summary>
public class JobExecutionLogListener : IJobListener
{
    private const int MaxErrorLength = 2000;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<JobExecutionLogListener> _logger;

    public JobExecutionLogListener(
        IServiceScopeFactory scopeFactory,
        ILogger<JobExecutionLogListener> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public string Name => nameof(JobExecutionLogListener);

    public async Task JobToBeExecuted(IJobExecutionContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var uowManager = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>();
            var logRepository = scope.ServiceProvider.GetRequiredService<IRepository<JobLog, Guid>>();
            var configRepository = scope.ServiceProvider.GetRequiredService<IRepository<JobConfig, Guid>>();
            var guidGenerator = scope.ServiceProvider.GetRequiredService<IGuidGenerator>();

            using var uow = uowManager.Begin(requiresNew: true, isTransactional: false);

            var jobConfigId = await ResolveJobConfigIdAsync(configRepository, context);
            if (jobConfigId is null)
            {
                // 非配置表托管的 Quartz 作业（框架后台工作者 / 自动注册的示例 Worker）：不写执行日志
                _logger.LogDebug("跳过未托管任务 {JobName} 的执行日志写入", context.JobDetail.Key.Name);
                return;
            }

            await logRepository.InsertAsync(
                new JobLog(guidGenerator.Create(), jobConfigId.Value, context.FireInstanceId, DateTime.UtcNow),
                autoSave: true);

            await uow.CompleteAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "写入任务开始日志失败：{JobName}", context.JobDetail.Key.Name);
        }
    }

    public Task JobExecutionVetoed(IJobExecutionContext context, CancellationToken cancellationToken = default)
    {
        return Task.CompletedTask;
    }

    public async Task JobWasExecuted(
        IJobExecutionContext context,
        JobExecutionException? jobException,
        CancellationToken cancellationToken = default)
    {
        try
        {
            using var scope = _scopeFactory.CreateScope();
            var uowManager = scope.ServiceProvider.GetRequiredService<IUnitOfWorkManager>();
            var logRepository = scope.ServiceProvider.GetRequiredService<IRepository<JobLog, Guid>>();
            var configRepository = scope.ServiceProvider.GetRequiredService<IRepository<JobConfig, Guid>>();
            var guidGenerator = scope.ServiceProvider.GetRequiredService<IGuidGenerator>();

            using var uow = uowManager.Begin(requiresNew: true, isTransactional: false);

            var log = await logRepository.FindAsync(x => x.FireInstanceId == context.FireInstanceId);
            var isNew = log is null;

            if (isNew)
            {
                // 开始事件没有对应日志（写入失败或事件顺序异常）时兜底补一行，
                // 但同样仅限配置表托管的作业，否则外键约束会再次失败
                var jobConfigId = await ResolveJobConfigIdAsync(configRepository, context);
                if (jobConfigId is null)
                {
                    _logger.LogDebug("跳过未托管任务 {JobName} 的执行日志写入", context.JobDetail.Key.Name);
                    return;
                }

                log = new JobLog(
                    guidGenerator.Create(),
                    jobConfigId.Value,
                    context.FireInstanceId,
                    DateTime.UtcNow);
            }

            log!.EndTime = DateTime.UtcNow;
            log.DurationMs = (long)Math.Max(context.JobRunTime.TotalMilliseconds, 0);

            if (jobException is null)
            {
                log.Status = context.CancellationToken.IsCancellationRequested
                    ? JobLogStatus.Cancelled
                    : JobLogStatus.Success;
            }
            else if (jobException.InnerException is OperationCanceledException)
            {
                log.Status = JobLogStatus.Cancelled;
            }
            else
            {
                log.Status = JobLogStatus.Failed;
                var error = jobException.ToString();
                log.ErrorMessage = error.Length > MaxErrorLength ? error[..MaxErrorLength] : error;
            }

            // 兜底新建的行必须走 Insert，实体不在库里直接 Update 会报并发异常
            if (isNew)
            {
                await logRepository.InsertAsync(log, autoSave: true);
            }
            else
            {
                await logRepository.UpdateAsync(log, autoSave: true);
            }

            await uow.CompleteAsync();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "写入任务结束日志失败：{JobName}", context.JobDetail.Key.Name);
        }
    }

    /// <summary>
    /// 解析作业对应的配置主键：优先取注册任务时写进 JobDataMap 的配置主键（并确认配置仍存在），
    /// 缺失时按全局唯一的 JobName 反查配置表；找不到对应配置（非配置表托管的作业）返回 null。
    /// </summary>
    private static async Task<Guid?> ResolveJobConfigIdAsync(
        IRepository<JobConfig, Guid> configRepository,
        IJobExecutionContext context)
    {
        var dataMap = context.MergedJobDataMap;

        if (dataMap.ContainsKey(AdminQuartz.JobConfigIdKey))
        {
            var raw = dataMap[AdminQuartz.JobConfigIdKey];
            var jobConfigId = raw switch
            {
                Guid g => g,
                string s when Guid.TryParse(s, out var parsed) => parsed,
                _ => Guid.Empty
            };

            // 配置可能在执行期间被删除（配置删除会同步移除作业，但已触发的实例仍可能走到这里），
            // 必须确认配置行还存在，否则插入日志会违反外键约束
            if (jobConfigId != Guid.Empty
                && await configRepository.FindAsync(jobConfigId) is not null)
            {
                return jobConfigId;
            }
        }

        var jobName = context.JobDetail.Key.Name;
        var config = await configRepository.FindAsync(x => x.JobName == jobName);
        return config?.Id;
    }
}
