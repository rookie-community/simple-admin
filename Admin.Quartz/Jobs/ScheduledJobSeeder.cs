using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Quartz;

namespace Admin.Jobs
{
    /// <summary>
    /// 示例作业播种：Quartz 当前使用内存存储，每次启动调度器都是空的，
    /// 这里补齐几个示例任务，保证「定时任务」页面一进去就有内容可看、可操作。
    /// 换成持久化存储后本类仍然安全：已存在的作业与触发器不会重复创建。
    /// </summary>
    public static class ScheduledJobSeeder
    {
        /// <summary>默认作业分组：页面上的任务都落在这个分组下。</summary>
        public const string DefaultGroup = "Admin";

        private const string SampleJobName = "sample-job";
        private const string HeartbeatJobName = "heartbeat-job";
        private const string AuditLogCleanupJobName = "audit-log-cleanup-job";

        public static async Task SeedAsync(IServiceProvider serviceProvider)
        {
            var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(ScheduledJobSeeder));

            try
            {
                var scheduler = await serviceProvider.GetRequiredService<ISchedulerFactory>().GetScheduler();

                if (!scheduler.IsStarted)
                {
                    await scheduler.Start();
                }

                foreach (var (name, displayName) in new[]
                         {
                             (SampleJobName, "示例任务"),
                             (HeartbeatJobName, "心跳任务"),
                             (AuditLogCleanupJobName, "审计日志清理")
                         })
                {
                    var descriptor = JobRegistry.All.FirstOrDefault(x => x.DisplayName == displayName);

                    if (descriptor is null)
                    {
                        continue;
                    }

                    await EnsureJobAsync(scheduler, name, descriptor);
                }

                logger.LogInformation("示例定时任务已就绪（分组 {Group}）", DefaultGroup);
            }
            catch (Exception ex)
            {
                // 播种失败不影响应用启动，页面上仍然可以手工新增任务
                logger.LogWarning(ex, "示例定时任务播种失败");
            }
        }

        private static async Task EnsureJobAsync(IScheduler scheduler, string name, JobTypeDescriptor descriptor)
        {
            var jobKey = new JobKey(name, DefaultGroup);

            if (!await scheduler.CheckExists(jobKey))
            {
                var job = JobBuilder.Create(descriptor.Type)
                    .WithIdentity(jobKey)
                    .WithDescription(descriptor.Description)
                    .StoreDurably()
                    .Build();

                await scheduler.AddJob(job, replace: true);
            }

            var triggerKey = new TriggerKey(name + "-trigger", DefaultGroup);

            if (!await scheduler.CheckExists(triggerKey))
            {
                var trigger = TriggerBuilder.Create()
                    .WithIdentity(triggerKey)
                    .ForJob(jobKey)
                    .WithDescription(descriptor.DisplayName)
                    .WithCronSchedule(descriptor.DefaultCron)
                    .Build();

                await scheduler.ScheduleJob(trigger);
            }
        }
    }
}
