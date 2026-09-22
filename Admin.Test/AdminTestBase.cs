using System.Threading.Tasks;
using Admin.Data;
using Admin.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp;
using Volo.Abp.Data;
using Volo.Abp.Identity;
using Volo.Abp.Testing;

namespace Admin.Test;

/// <summary>
/// Admin 集成测试基类。
///
/// 可重复运行策略：
///  - 唯一库名由 <see cref="AdminTestModule.TestDatabaseName"/> 在进程启动时生成，
///    并通过 <see cref="AdminTestModule"/> 的 <c>AbpDbContextOptions</c> 配置注入，实现跨运行隔离。
///  - 每个测试进程首次构造测试类时，对唯一测试库执行一次 EF Core 迁移 + 数据播种（幂等）。
///    仅播种 ABP 标准种子（admin 用户 / admin 角色及其全域权限），保证受 [Authorize] 保护的服务可调用；
///    由于每次运行都是全新库，播种结果确定且不会在运行间互相污染。
///  - 测试只做只读 / 确定性断言，因此连续执行结果稳定。
///
/// 数据库复用 LocalDB（与生产一致的 SQL Server 方言），不改造为 SQLite。
/// </summary>
public abstract class AdminTestBase : AbpIntegratedTest<AdminTestModule>
{
    private static readonly SemaphoreSlim PrepareLock = new(1, 1);
    private static bool _databasePrepared;

    protected AdminTestBase()
    {
        EnsureDatabasePreparedAsync().GetAwaiter().GetResult();
    }

    protected override void SetAbpApplicationCreationOptions(AbpApplicationCreationOptions options)
    {
        options.UseAutofac();
    }

    /// <summary>对唯一测试库执行一次「迁移 + 播种」（进程内幂等）。</summary>
    private async Task EnsureDatabasePreparedAsync()
    {
        if (_databasePrepared)
        {
            return;
        }

        await PrepareLock.WaitAsync();
        try
        {
            if (_databasePrepared)
            {
                return;
            }

            using var scope = ServiceProvider.CreateScope();

            var dbContext = scope.ServiceProvider.GetRequiredService<AdminDbContext>();
            await dbContext.Database.MigrateAsync();

            var dataSeeder = scope.ServiceProvider.GetRequiredService<IDataSeeder>();
            await dataSeeder.SeedAsync(new DataSeedContext()
                .WithProperty(
                    IdentityDataSeedContributor.AdminEmailPropertyName,
                    AdminConsts.AdminEmailDefaultValue)
                .WithProperty(
                    IdentityDataSeedContributor.AdminPasswordPropertyName,
                    AdminConsts.AdminPasswordDefaultValue));

            _databasePrepared = true;
        }
        finally
        {
            PrepareLock.Release();
        }
    }
}
