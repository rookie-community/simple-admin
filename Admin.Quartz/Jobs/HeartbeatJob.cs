using Microsoft.Extensions.Logging;
using Quartz;
using Volo.Abp.DependencyInjection;

namespace Admin.Jobs
{
    /// <summary>
    /// 心跳任务：周期性写一条运行日志，可用于验证调度器与自定义任务的调度是否正常。
    /// </summary>
    [DisallowConcurrentExecution]
    public class HeartbeatJob : IJob, ITransientDependency
    {
        private readonly ILogger<HeartbeatJob> _logger;

        public HeartbeatJob(ILogger<HeartbeatJob> logger)
        {
            _logger = logger;
        }

        public Task Execute(IJobExecutionContext context)
        {
            _logger.LogInformation("[HeartbeatJob] 服务心跳：{Time:yyyy-MM-dd HH:mm:ss}", DateTime.Now);
            return Task.CompletedTask;
        }
    }
}
