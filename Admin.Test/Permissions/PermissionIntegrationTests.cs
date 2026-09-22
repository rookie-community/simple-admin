using System;
using System.Linq;
using System.Threading.Tasks;
using Admin.Permissions;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;

namespace Admin.Test.Permissions;

/// <summary>
/// 权限读写集成测试（直接基于 ABP 的 IPermissionAppService 读写，与角色 / 用户管理页面的权限配置同源）。
/// 覆盖：写入后读回一致；提交是覆盖式、未提交项被回收。
///
/// 说明：ABP 的 <see cref="PermissionAppService.UpdateAsync"/> 仅对「请求中显式列出的权限」调用
/// SetAsync(name, provider, key, isGranted)；未列入请求项的权限不会被触碰。因此「覆盖式 / 未提交项被回收」
/// 的语义必须由「提交完整权限列表」来体现（与前端权限配置页的行为一致）：把某权限显式置为
/// IsGranted=false 即视为回收。本测试即按此完整列表方式提交，验证覆盖与回收。
/// </summary>
[TestClass]
public class PermissionIntegrationTests : AdminTestBase
{
    private readonly IIdentityRoleAppService _roleAppService;
    private readonly IPermissionAppService _permissionAppService;
    private readonly IPermissionGrantRepository _grantRepository;

    public PermissionIntegrationTests()
    {
        _roleAppService = GetRequiredService<IIdentityRoleAppService>();
        _permissionAppService = GetRequiredService<IPermissionAppService>();
        _grantRepository = GetRequiredService<IPermissionGrantRepository>();
    }

    private static string Unique(string prefix) => $"{prefix}_{Guid.NewGuid():N}";

    [TestMethod]
    public async Task Permission_Update_Should_WriteReadBack_Consistently_And_Be_Overwrite()
    {
        var roleName = Unique("itest_perm");
        var createdRole = await _roleAppService.CreateAsync(new IdentityRoleCreateDto
        {
            Name = roleName,
            IsPublic = true,
            IsDefault = false
        });

        // 取完整权限列表，选出两个不同权限用于覆盖测试
        var all = await _permissionAppService.GetAsync(PermissionProviders.Role, roleName);
        var allPerms = all.Groups.SelectMany(g => g.Permissions).ToList();
        Assert.IsTrue(allPerms.Count > 1, "应至少有两个可授权权限用于覆盖测试。");
        var p1 = allPerms[0];
        var p2 = allPerms[1];

        // 第一次提交：仅 p1 授权（其余显式 false）
        await _permissionAppService.UpdateAsync(PermissionProviders.Role, roleName, BuildFullList(allPerms, p1.Name));
        var afterFirst = await _permissionAppService.GetAsync(PermissionProviders.Role, roleName);
        Assert.IsTrue(Find(afterFirst, p1.Name).IsGranted, "写入后读回应一致：p1 已授权。");
        Assert.IsFalse(Find(afterFirst, p2.Name).IsGranted, "未提交的 p2 应保持未授权。");

        // 第二次提交（覆盖式）：p1 置 false（回收），p2 置 true
        var afterFirstAll = await _permissionAppService.GetAsync(PermissionProviders.Role, roleName);
        await _permissionAppService.UpdateAsync(PermissionProviders.Role, roleName, BuildFullList(afterFirstAll.Groups.SelectMany(g => g.Permissions).ToList(), p2.Name));

        var afterSecond = await _permissionAppService.GetAsync(PermissionProviders.Role, roleName);
        Assert.IsFalse(Find(afterSecond, p1.Name).IsGranted, "覆盖提交后，未再提交的 p1 应被回收（false）。");
        Assert.IsTrue(Find(afterSecond, p2.Name).IsGranted, "覆盖提交后，p2 应已授权。");

        // 库内 AbpPermissionGrants 应仅含 p2，不再含 p1
        var grants = await _grantRepository.GetListAsync(PermissionProviders.Role, roleName);
        Assert.IsFalse(grants.Any(g => g.Name == p1.Name), "库内不应残留 p1 授权行（覆盖回收）。");
        Assert.IsTrue(grants.Any(g => g.Name == p2.Name), "库内应存在 p2 授权行。");

        // 清理
        await _roleAppService.DeleteAsync(createdRole.Id);
    }

    private static UpdatePermissionsDto BuildFullList(System.Collections.Generic.List<PermissionGrantInfoDto> perms, string grantedName) =>
        new()
        {
            Permissions = perms
                .Select(p => new UpdatePermissionDto { Name = p.Name, IsGranted = p.Name == grantedName })
                .ToArray()
        };

    private static PermissionGrantInfoDto Find(GetPermissionListResultDto result, string name) =>
        result.Groups.SelectMany(g => g.Permissions).First(p => p.Name == name);
}
