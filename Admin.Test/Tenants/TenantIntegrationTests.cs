using System;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.TenantManagement;

namespace Admin.Test.Tenants;

/// <summary>
/// 租户模块集成测试：真实读写数据库。
/// 覆盖：新建租户 → 按 Id 查回断言（应用服务 + 仓储直读）→ 清理（删除租户）。
/// 现有冒烟测试只覆盖租户列表，本类补上「新建 + 查回」闭环。
/// </summary>
[TestClass]
public class TenantIntegrationTests : AdminTestBase
{
    private readonly ITenantAppService _tenantAppService;
    private readonly ITenantRepository _tenantRepository;

    public TenantIntegrationTests()
    {
        _tenantAppService = GetRequiredService<ITenantAppService>();
        _tenantRepository = GetRequiredService<ITenantRepository>();
    }

    private static string Unique(string prefix) => $"{prefix}_{Guid.NewGuid():N}";

    [TestMethod]
    public async Task Tenant_Should_Create_ReadBack_And_Cleanup()
    {
        var tenantName = Unique("itest_tenant");
        var created = await _tenantAppService.CreateAsync(new TenantCreateDto
        {
            Name = tenantName,
            AdminEmailAddress = $"admin@{tenantName}.example.com",
            AdminPassword = "1q2w3E*AbcX"
        });

        Assert.IsNotNull(created, "新建租户不应返回 null。");
        Assert.AreNotEqual(Guid.Empty, created.Id, "新建租户应有非空 Id。");
        Assert.AreEqual(tenantName, created.Name);

        // 按 Id 查回（应用服务层）
        var byId = await _tenantAppService.GetAsync(created.Id);
        Assert.IsNotNull(byId, "按 Id 应能查回新建租户。");
        Assert.AreEqual(tenantName, byId.Name);

        // 仓储直读（证明真实落库）
        var fromDb = await _tenantRepository.FindByNameAsync(tenantName);
        Assert.IsNotNull(fromDb, "库中应能按名称查到该租户（真实读写数据库）。");
        Assert.AreEqual(created.Id, fromDb!.Id, "库内租户 Id 应与写入一致。");

        // 清理
        await _tenantAppService.DeleteAsync(created.Id);
        Assert.IsNull(await _tenantRepository.FindByNameAsync(tenantName),
            "租户删除后库内不应再存在该租户。");
    }
}
