using Admin.Jobs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Quartz;
using Quartz.Impl.Matchers;
using Volo.Abp;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.BackgroundJobs.Quartz;
using Volo.Abp.BackgroundWorkers.Quartz;
using Volo.Abp.Modularity;
using Volo.Abp.Quartz;
using Volo.Abp.Threading;

namespace Admin;

[DependsOn(
    typeof(AbpQuartzModule),
    typeof(AbpBackgroundJobsQuartzModule),
    typeof(AbpBackgroundWorkersQuartzModule),
    typeof(AdminDomainModule),
    typeof(AdminApplicationContractsModule)
    )]
public class AdminQuartzModule : AbpModule
{
    public override void PreConfigureServices(ServiceConfigurationContext context)
    {
        var configuration = context.Services.GetConfiguration();

        PreConfigure<AbpQuartzOptions>(options =>
        {
            options.Configurator = configure =>
            {
                // 调度器使用内存存储（RAMJobStore）：任务配置持久化在 AppJobConfigs 表中，
                // 启动时由 SyncAllAsync 按配置表重新注册启用中的任务，重启不会丢失配置。
                configure.UseInMemoryStore();

                // 可选：换成 Quartz 原生持久化存储（以 SQL Server 为例）
                //configure.UsePersistentStore(storeOptions =>
                //{
                //    storeOptions.UseProperties = true;
                //    storeOptions.UseSqlServer(configuration.GetConnectionString("Quartz"));
                //    storeOptions.UseClustering(c =>
                //    {
                //        c.CheckinMisfireThreshold = TimeSpan.FromSeconds(20);
                //        c.CheckinInterval = TimeSpan.FromSeconds(10);
                //    });
                //});

                // 线程池配置（强类型）
                configure.UseDefaultThreadPool(tp =>
                {
                    tp.MaxConcurrency = 10;
                });
            };
        });
    }

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        Configure<AbpBackgroundJobQuartzOptions>(options =>
        {
            options.RetryCount = 1;
            options.RetryIntervalMillisecond = 1000;
        });

        // BackgroundJobs 启用
        Configure<AbpBackgroundJobOptions>(options =>
        {
            options.IsJobExecutionEnabled = true;
        });

        // 后台作业 Worker 配置：
        // 社区版 BackgroundJobWorker 轮询 AbpBackgroundJobs 表拾取作业，
        // 这里显式写出与框架默认一致的值作为调优入口——
        // JobPollPeriod 调小可提升队列响应速度，但会增加数据库轮询压力；
        // MaxJobFetchCount 调大可提高吞吐，但单次拾取事务持锁时间变长。
        Configure<AbpBackgroundJobWorkerOptions>(options =>
        {
            options.JobPollPeriod = 5000;   // 轮询间隔（毫秒），框架默认 5000
            options.MaxJobFetchCount = 10;  // 单次拾取的最大作业数，框架默认 10
        });

        // BackgroundWorkers 配置
        Configure<AbpBackgroundWorkerQuartzOptions>(options =>
        {
            options.IsAutoRegisterEnabled = true; // 自动注册 Worker
        });

        // 配置表驱动的调度桥接与执行日志监听器
        context.Services.AddSingleton<JobExecutionLogListener>();
        context.Services.AddTransient<QuartzJobScheduler>();
    }

    public override void OnApplicationInitialization(ApplicationInitializationContext context)
    {
        // AbpQuartzModule 已在本模块之前启动调度器；这里挂上全局执行日志监听器，
        // 并按 AppJobConfigs 配置表把启用中的任务同步进调度器
        AsyncHelper.RunSync(() => InitializeSchedulerAsync(context.ServiceProvider));
    }

    private static async Task InitializeSchedulerAsync(IServiceProvider serviceProvider)
    {
        var logger = serviceProvider.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(AdminQuartzModule));

        try
        {
            var scheduler = await serviceProvider.GetRequiredService<ISchedulerFactory>().GetScheduler();

            if (!scheduler.IsStarted)
            {
                await scheduler.Start();
            }

            var listener = serviceProvider.GetRequiredService<JobExecutionLogListener>();
            var listenerManager = scheduler.ListenerManager;

            if (listenerManager != null && listenerManager.GetJobListeners().All(x => x.Name != listener.Name))
            {
                listenerManager.AddJobListener(listener, GroupMatcher<JobKey>.AnyGroup());
            }

            await serviceProvider.GetRequiredService<QuartzJobScheduler>().SyncAllAsync();
        }
        catch (Exception ex)
        {
            // 初始化失败不影响应用启动，页面上仍然可以手工维护任务
            logger.LogWarning(ex, "初始化任务调度器或同步任务配置失败");
        }
    }
}
