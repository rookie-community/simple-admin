using Admin.EntityFrameworkCore;
using Admin.Security;
using Admin.Test.Fakes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Moq;
using Quartz;
using Volo.Abp;
using Volo.Abp.AspNetCore.TestBase;
using Volo.Abp.Autofac;
using Volo.Abp.BackgroundWorkers;
using Volo.Abp.Emailing;
using Volo.Abp.EntityFrameworkCore;
using Volo.Abp.Modularity;

namespace Admin.Test;

/// <summary>
/// Admin.Test 的 ABP 集成测试宿主模块。
///
/// 依赖：
///  - <see cref="AdminApplicationModule"/>：提供应用服务（TenantAppService 等）
///  - <see cref="AdminEntityFrameworkCoreModule"/>：提供 EF Core + SqlServer 数据访问
///  - <see cref="AbpTestBaseModule"/>：ABP 测试基座（AbpIntegratedTest 必需）
///  - <see cref="AbpAspNetCoreTestBaseModule"/>：ASP.NET Core 测试基座
///
/// 数据库策略：复用 LocalDB（与生产相同的 SQL Server 方言），不做 SQLite 改造。
/// 通过 <see cref="AbpDbContextOptions.Configure"/> 把连接字符串指向本次运行唯一的库名，
/// 实现跨运行隔离与可重复执行。
/// </summary>
[Volo.Abp.Modularity.DependsOn(
    typeof(AdminApplicationModule),
    typeof(AdminEntityFrameworkCoreModule),
    typeof(AbpTestBaseModule),
    typeof(AbpAspNetCoreTestBaseModule),
    typeof(AbpAutofacModule)
)]
public class AdminTestModule : AbpModule
{
    /// <summary>本次测试进程使用的唯一数据库名（跨运行隔离）。</summary>
    public static readonly string TestDatabaseName =
        "AdminTest_" + Guid.NewGuid().ToString("N")[..8];

    /// <summary>指向本次测试唯一库名的 LocalDB 连接字符串。</summary>
    public static string TestConnectionString =>
        $"Server=(LocalDb)\\MSSQLLocalDB;Database={TestDatabaseName};Trusted_Connection=True;TrustServerCertificate=true;Connect Timeout=120";

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        // 让测试程序集参与 ABP 约定式注册（FakeCurrentPrincipalAccessor 依赖 ReplaceServices=true 生效）。
        context.Services.AddAssemblyOf<AdminTestModule>();

        // 测试宿主禁用后台 Worker：AdminApplicationModule -> AdminQuartzModule 会在应用初始化阶段
        // 解析 Quartz 的 IBackgroundWorkerManager（进而解析 Quartz IScheduler，其工厂基于
        // AsyncHelper.RunSync 在容器构建期执行），在 AbpIntegratedTest 的子容器生命周期下会抛
        // ObjectDisposedException（LoggerFactory 已释放），与测试目标（只读断言）无关。
        // 这里同时：
        //  1) 关闭后台 Worker 启动开关；
        //  2) 把 IBackgroundWorkerManager 替换为默认的内存实现，避免解析 Quartz IScheduler。
        Configure<AbpBackgroundWorkerOptions>(options =>
        {
            options.IsEnabled = false;
        });

        context.Services.Replace(
            ServiceDescriptor.Singleton<IBackgroundWorkerManager, BackgroundWorkerManager>());

        // AbpQuartzModule 会在 OnApplicationInitializationAsync 中直接解析 Quartz 的 IScheduler 并启动。
        // Quartz 的 LogProvider 是进程级静态单例，会持有首个测试容器已释放的 LoggerFactory，
        // 导致同一进程内第 2 个及之后的测试实例在构建 IScheduler 时抛 ObjectDisposedException。
        // 测试只需只读断言、不依赖后台调度，故用空的 IScheduler 替身覆盖该注册。
        context.Services.Replace(
            ServiceDescriptor.Singleton(CreateNoopScheduler()));

        // 覆盖 EF Core 的 DbContext 配置，使其指向唯一测试库：
        // 由于本项目的 AdminEntityFrameworkCoreModule 已 UseSqlServer()，
        // 这里用同一 provider 但换连接字符串，保证 SQL Server 方言与初始迁移可直接套用。
        Configure<AbpDbContextOptions>(options =>
        {
            options.Configure(abpDbContextConfigurationContext =>
            {
                abpDbContextConfigurationContext.DbContextOptions.UseSqlServer(TestConnectionString);
            });
        });
    }

    /// <summary>
    /// 在全部模块 ConfigureServices 完成后，把邮件与短信发送器替换为测试替身：
    /// 避免真实外发，同时可断言验证码内容（替换放在 PostConfigureServices 才稳定，
    /// 因为各模块程序集的约定注册发生在各自 ConfigureServices 之前）。
    /// </summary>
    public override void PostConfigureServices(ServiceConfigurationContext context)
    {
        context.Services.Replace(ServiceDescriptor.Transient<IEmailSender, FakeEmailSender>());
        context.Services.Replace(ServiceDescriptor.Transient<IAdminSmsSender, FakeAdminSmsSender>());
    }

    /// <summary>
    /// 构造一个空的 <see cref="IScheduler"/> 替身：
    /// - <c>IsStarted</c> 返回 false，避免 Shutdown 被触发；
    /// - <c>Start</c>/<c>Shutdown</c> 等常见调用返回已完成 Task；
    /// 其余成员使用 Moq 默认行为（返回默认值）。
    /// </summary>
    private static IScheduler CreateNoopScheduler()
    {
        var scheduler = new Mock<IScheduler>();

        scheduler.SetupGet(s => s.IsStarted).Returns(false);
        scheduler.SetupGet(s => s.InStandbyMode).Returns(false);
        scheduler.SetupGet(s => s.IsShutdown).Returns(true);
        scheduler
            .Setup(s => s.Start(It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        scheduler
            .Setup(s => s.Shutdown(It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        scheduler
            .Setup(s => s.Standby(It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        return scheduler.Object;
    }
}
