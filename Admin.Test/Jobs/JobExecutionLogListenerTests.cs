using Admin.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Quartz;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Uow;

namespace Admin.Test.Jobs;

/// <summary>
/// 执行日志监听器 <see cref="JobExecutionLogListener"/> 集成测试（真实读写数据库）。
/// 回归场景：AppJobLogs.JobConfigId 有外键指向 AppJobConfigs，
/// 全局监听器若对没有配置行的 Quartz 作业（自动注册的 TestWorker、ABP 自带后台工作者）写日志，
/// 会因外键约束失败并持续刷错误日志。
/// </summary>
[TestClass]
public class JobExecutionLogListenerTests : AdminTestBase
{
    private readonly JobExecutionLogListener _listener;
    private readonly IRepository<JobLog, Guid> _logRepository;
    private readonly IRepository<JobConfig, Guid> _configRepository;
    private readonly IGuidGenerator _guidGenerator;

    public JobExecutionLogListenerTests()
    {
        var scopeFactory = GetRequiredService<IServiceScopeFactory>();
        _listener = new JobExecutionLogListener(scopeFactory, NullLogger<JobExecutionLogListener>.Instance);
        _logRepository = GetRequiredService<IRepository<JobLog, Guid>>();
        _configRepository = GetRequiredService<IRepository<JobConfig, Guid>>();
        _guidGenerator = GetRequiredService<IGuidGenerator>();
    }

    [TestMethod]
    public async Task Unmanaged_Job_Should_Be_Skipped_Without_Log_Row()
    {
        // 模拟 TestWorker：Quartz 调度器里存在，但 AppJobConfigs 没有对应配置行
        var context = new FakeJobExecutionContext("TestWorker", NewFireInstanceId());

        await _listener.JobToBeExecuted(context);
        await _listener.JobWasExecuted(context, null);

        var fireInstanceId = context.FireInstanceId;
        var count = await WithUowAsync(async () =>
            (await _logRepository.GetListAsync(x => x.FireInstanceId == fireInstanceId)).Count);
        Assert.AreEqual(0, count, "未托管任务不应写入执行日志（外键约束会失败）。");
    }

    [TestMethod]
    public async Task Job_With_Stale_ConfigId_Should_Be_Skipped()
    {
        // JobDataMap 里带着已被删除的配置主键，且按名称也查不到配置：
        // 修复前会直接把不存在的 JobConfigId 插入日志，触发 FK_AppJobLogs_AppJobConfigs_JobConfigId 冲突
        var context = new FakeJobExecutionContext("itest_unmanaged_" + Guid.NewGuid().ToString("N")[..8], NewFireInstanceId());
        context.MergedJobDataMap[AdminQuartz.JobConfigIdKey] = Guid.NewGuid();

        await _listener.JobToBeExecuted(context);
        await _listener.JobWasExecuted(context, null);

        var fireInstanceId = context.FireInstanceId;
        var count = await WithUowAsync(async () =>
            (await _logRepository.GetListAsync(x => x.FireInstanceId == fireInstanceId)).Count);
        Assert.AreEqual(0, count, "配置已不存在的任务不应写入执行日志。");
    }

    [TestMethod]
    public async Task Managed_Job_Should_Write_Start_And_End_Log()
    {
        var jobName = "itest_job_" + Guid.NewGuid().ToString("N")[..8];
        var configId = _guidGenerator.Create();

        await WithUowAsync(async () =>
            await _configRepository.InsertAsync(
                new JobConfig(configId, jobName, "集成测试任务", typeof(SampleJob).FullName!, "0 0 0 1 1 ? *"),
                autoSave: true));

        try
        {
            var context = new FakeJobExecutionContext(jobName, NewFireInstanceId(), TimeSpan.FromMilliseconds(123));
            context.MergedJobDataMap[AdminQuartz.JobConfigIdKey] = configId;

            await _listener.JobToBeExecuted(context);

            var running = await WithUowAsync(async () =>
                await _logRepository.FindAsync(x => x.FireInstanceId == context.FireInstanceId));
            Assert.IsNotNull(running, "开始事件应写入一行 Running 日志。");
            Assert.AreEqual(configId, running!.JobConfigId, "日志应关联到配置主键。");
            Assert.AreEqual(JobLogStatus.Running, running.Status);

            await _listener.JobWasExecuted(context, null);

            var finished = await WithUowAsync(async () =>
                await _logRepository.FindAsync(x => x.FireInstanceId == context.FireInstanceId));
            Assert.IsNotNull(finished);
            Assert.AreEqual(JobLogStatus.Success, finished!.Status, "正常结束应更新为成功状态。");
            Assert.IsTrue(finished.EndTime.HasValue, "结束时间应被回填。");
            Assert.AreEqual(123, finished.DurationMs, "耗时应取 JobRunTime。");
            Assert.IsNull(finished.ErrorMessage, "成功时不应有异常信息。");
            Assert.AreEqual(1, await WithUowAsync(async () =>
                (await _logRepository.GetListAsync(x => x.FireInstanceId == context.FireInstanceId)).Count), "同一次触发只应有一行日志。");
        }
        finally
        {
            // 删除配置：日志随外键级联删除，保证用例可重复运行
            await WithUowAsync(async () =>
            {
                await _configRepository.DeleteAsync(configId, autoSave: true);
                return true;
            });
        }
    }

    [TestMethod]
    public async Task Job_Without_ConfigId_In_DataMap_Should_Resolve_By_Name()
    {
        var jobName = "itest_job_" + Guid.NewGuid().ToString("N")[..8];
        var configId = _guidGenerator.Create();

        await WithUowAsync(async () =>
            await _configRepository.InsertAsync(
                new JobConfig(configId, jobName, "按名称回查配置", typeof(SampleJob).FullName!, "0 0 0 1 1 ? *"),
                autoSave: true));

        try
        {
            var context = new FakeJobExecutionContext(jobName, NewFireInstanceId());

            await _listener.JobToBeExecuted(context);
            await _listener.JobWasExecuted(context, null);

            var log = await WithUowAsync(async () =>
                await _logRepository.FindAsync(x => x.FireInstanceId == context.FireInstanceId));
            Assert.IsNotNull(log, "缺少 JobDataMap 配置主键时应按 JobName 回查配置并记账。");
            Assert.AreEqual(configId, log!.JobConfigId);
            Assert.AreEqual(JobLogStatus.Success, log.Status);
        }
        finally
        {
            await WithUowAsync(async () =>
            {
                await _configRepository.DeleteAsync(configId, autoSave: true);
                return true;
            });
        }
    }

    private static string NewFireInstanceId() => "itest_" + Guid.NewGuid().ToString("N");

    private async Task<T> WithUowAsync<T>(Func<Task<T>> action)
    {
        var uowManager = GetRequiredService<IUnitOfWorkManager>();
        using var uow = uowManager.Begin(requiresNew: true, isTransactional: false);
        var result = await action();
        await uow.CompleteAsync();
        return result;
    }

    /// <summary>监听器只用到 JobDetail / MergedJobDataMap / FireInstanceId / JobRunTime / CancellationToken，其余成员返回默认值即可。</summary>
    private sealed class FakeJobExecutionContext : IJobExecutionContext
    {
        private readonly JobDataMap _dataMap = new();

        public FakeJobExecutionContext(string jobName, string fireInstanceId, TimeSpan? jobRunTime = null)
        {
            JobDetail = JobBuilder.Create<SampleJob>()
                .WithIdentity(jobName, AdminQuartz.DefaultJobGroup)
                .Build();
            FireInstanceId = fireInstanceId;
            JobRunTime = jobRunTime ?? TimeSpan.Zero;
            MergedJobDataMap = _dataMap;
        }

        public IScheduler Scheduler => throw new NotSupportedException();
        public ITrigger Trigger => throw new NotSupportedException();
        public ICalendar? Calendar => null;
        public bool Recovering => false;
        public TriggerKey RecoveringTriggerKey => throw new NotSupportedException();
        public int RefireCount => 0;
        public JobDataMap MergedJobDataMap { get; }
        public IJobDetail JobDetail { get; }
        public IJob JobInstance => throw new NotSupportedException();
        public DateTimeOffset FireTimeUtc => DateTimeOffset.UtcNow;
        public DateTimeOffset? ScheduledFireTimeUtc => null;
        public DateTimeOffset? PreviousFireTimeUtc => null;
        public DateTimeOffset? NextFireTimeUtc => null;
        public string FireInstanceId { get; }
        public object? Result { get; set; }
        public TimeSpan JobRunTime { get; set; }
        public CancellationToken CancellationToken => default;

        public void Put(object key, object value) => _dataMap[key.ToString()!] = value;

        public object? Get(object key) => _dataMap.TryGetValue(key.ToString()!, out var value) ? value : null;
    }
}
