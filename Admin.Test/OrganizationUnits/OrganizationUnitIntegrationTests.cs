using System;
using System.Linq;
using System.Threading.Tasks;
using Admin.OrganizationUnits;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Identity;

namespace Admin.Test.OrganizationUnits;

/// <summary>
/// 组织单元模块集成测试（使用项目自建的 IOrganizationUnitAppService）：真实读写数据库。
/// 覆盖：新建机构 → 加入成员（用户）→ 查回成员断言 → 清理（移除成员 + 删除机构 + 删除预备用户）。
/// </summary>
[TestClass]
public class OrganizationUnitIntegrationTests : AdminTestBase
{
    private readonly IOrganizationUnitAppService _ouAppService;
    private readonly IIdentityUserAppService _userAppService;

    public OrganizationUnitIntegrationTests()
    {
        _ouAppService = GetRequiredService<IOrganizationUnitAppService>();
        _userAppService = GetRequiredService<IIdentityUserAppService>();
    }

    private static string Unique(string prefix) => $"{prefix}_{Guid.NewGuid():N}";

    private const string StrongPassword = "1q2w3E*AbcX";

    [TestMethod]
    public async Task OrganizationUnit_Should_Create_AddMember_ReadBack_And_Cleanup()
    {
        // 预备一个真实用户作为成员
        var userName = Unique("itest_ou_user");
        var user = await _userAppService.CreateAsync(new IdentityUserCreateDto
        {
            UserName = userName,
            Email = $"{userName}@example.com",
            Password = StrongPassword,
            RoleNames = Array.Empty<string>()
        });
        Assert.AreNotEqual(Guid.Empty, user.Id, "预备成员用户应创建成功。");

        // 新建机构
        var ouName = Unique("itest_ou");
        var ou = await _ouAppService.CreateAsync(new CreateOrganizationUnitInput
        {
            DisplayName = ouName
        });
        Assert.IsNotNull(ou, "新建机构不应返回 null。");
        Assert.AreNotEqual(Guid.Empty, ou.Id, "新建机构应有非空 Id。");
        Assert.AreEqual(ouName, ou.DisplayName);

        // 加成员
        await _ouAppService.AddUsersAsync(new UpdateOrganizationUnitMembersInput
        {
            OrganizationUnitId = ou.Id,
            Ids = new[] { user.Id }
        });

        // 查回成员（应用服务层，真实读库）
        var members = await _ouAppService.GetUsersAsync(new GetOrganizationUnitMembersInput
        {
            OrganizationUnitId = ou.Id,
            MaxResultCount = 20
        });
        Assert.IsTrue(members.Items.Any(m => m.Id == user.Id),
            "组织单元成员列表应包含刚加入的用户（证明真实落库读回）。");

        // 清理：先移除成员，再删机构，最后删预备用户
        await _ouAppService.RemoveUsersAsync(new UpdateOrganizationUnitMembersInput
        {
            OrganizationUnitId = ou.Id,
            Ids = new[] { user.Id }
        });
        await _ouAppService.DeleteAsync(ou.Id);
        await _userAppService.DeleteAsync(user.Id);
    }
}
