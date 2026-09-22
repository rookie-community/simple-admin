using System;
using System.Linq;
using System.Threading.Tasks;
using Admin.Permissions;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Identity;
using Volo.Abp.PermissionManagement;

namespace Admin.Test.Roles;

/// <summary>
/// 角色模块集成测试：真实读写数据库。
/// 覆盖：新建角色 → 授予某权限 → 查回断言（应用服务 + AbpPermissionGrants 表）→ 删除角色。
/// </summary>
[TestClass]
public class RoleIntegrationTests : AdminTestBase
{
    private readonly IIdentityRoleAppService _roleAppService;
    private readonly IPermissionAppService _permissionAppService;
    private readonly IPermissionGrantRepository _grantRepository;
    private readonly IIdentityRoleRepository _roleRepository;

    public RoleIntegrationTests()
    {
        _roleAppService = GetRequiredService<IIdentityRoleAppService>();
        _permissionAppService = GetRequiredService<IPermissionAppService>();
        _grantRepository = GetRequiredService<IPermissionGrantRepository>();
        _roleRepository = GetRequiredService<IIdentityRoleRepository>();
    }

    private static string Unique(string prefix) => $"{prefix}_{Guid.NewGuid():N}";

    [TestMethod]
    public async Task Role_Should_Create_GrantPermission_ReadBack_And_Delete()
    {
        var roleName = Unique("itest_role");
        var created = await _roleAppService.CreateAsync(new IdentityRoleCreateDto
        {
            Name = roleName,
            IsPublic = true,
            IsDefault = false
        });

        Assert.IsNotNull(created, "新建角色不应返回 null。");
        Assert.AreNotEqual(Guid.Empty, created.Id, "新建角色应有非空 Id。");
        Assert.AreEqual(roleName, created.Name);

        // 取一个适用于 Role 提供者的权限用于授权
        var perms = await _permissionAppService.GetAsync(PermissionProviders.Role, roleName);
        var target = perms.Groups.SelectMany(g => g.Permissions).First();
        Assert.IsNotNull(target, "应能取到用于授权的权限定义。");

        // 授予该权限（覆盖式提交：只有 target 置为已授权）
        await _permissionAppService.UpdateAsync(PermissionProviders.Role, roleName, new UpdatePermissionsDto
        {
            Permissions = perms.Groups
                .SelectMany(g => g.Permissions)
                .Select(p => new UpdatePermissionDto { Name = p.Name, IsGranted = p.Name == target.Name })
                .ToArray()
        });

        // 查回断言：应用服务层该权限已授权
        var after = await _permissionAppService.GetAsync(PermissionProviders.Role, roleName);
        var afterTarget = after.Groups.SelectMany(g => g.Permissions).First(p => p.Name == target.Name);
        Assert.IsTrue(afterTarget.IsGranted, "授权后应用服务读回应仍为已授权。");

        // 查回断言：AbpPermissionGrants 表真实存在该行
        var grants = await _grantRepository.GetListAsync(PermissionProviders.Role, roleName);
        Assert.IsTrue(grants.Any(g => g.Name == target.Name),
            "AbpPermissionGrants 表应真实存在该角色的授权行（证明真实落库）。");

        // 删除角色（清理）；其权限授予应级联回收
        await _roleAppService.DeleteAsync(created.Id);

        var grantsAfterDelete = await _grantRepository.GetListAsync(PermissionProviders.Role, roleName);
        Assert.IsFalse(grantsAfterDelete.Any(g => g.Name == target.Name),
            "角色删除后其权限授予应被级联回收。");
        Assert.IsNull(await _roleRepository.FindByNormalizedNameAsync(roleName.ToUpperInvariant()),
            "角色删除后库内不应再存在该角色。");
    }
}
