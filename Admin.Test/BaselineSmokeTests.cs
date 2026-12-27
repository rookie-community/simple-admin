using Admin.Permissions;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.PermissionManagement;
using Volo.Abp.Settings;
using Volo.Abp.TenantManagement;

namespace Admin.Test;

/// <summary>
/// 基线冒烟测试：验证核心 ABP 定义可解析、租户应用服务可查询。
///
/// 全部为只读 / 确定性断言，不新增权限定义、不依赖全库播种，
/// 因此可在同一数据库上重复执行且结果稳定。
/// </summary>
[TestClass]
public class BaselineSmokeTests : AdminTestBase
{
    private readonly IPermissionDefinitionManager _permissionDefinitionManager;
    private readonly IPermissionAppService _permissionAppService;
    private readonly ISettingDefinitionManager _settingDefinitionManager;
    private readonly ITenantAppService _tenantAppService;

    public BaselineSmokeTests()
    {
        _permissionDefinitionManager = GetRequiredService<IPermissionDefinitionManager>();
        _permissionAppService = GetRequiredService<IPermissionAppService>();
        _settingDefinitionManager = GetRequiredService<ISettingDefinitionManager>();
        _tenantAppService = GetRequiredService<ITenantAppService>();
    }

    /// <summary>
    /// 权限定义可解析：AdminPermissions.GroupName 分组应存在（只读断言，不新增权限定义）。
    /// </summary>
    [TestMethod]
    public async Task Permission_Definitions_Should_Contain_Admin_Group()
    {
        var groups = await _permissionDefinitionManager.GetGroupsAsync();

        var adminGroup = groups.FirstOrDefault(g => g.Name == AdminPermissions.GroupName);
        Assert.IsNotNull(adminGroup, $"应存在权限分组 '{AdminPermissions.GroupName}'。");

        // 定义集合非空（Admin 分组本身至少是一个可见分组）
        Assert.IsTrue(groups.Any(), "权限定义集合不应为空。");
    }

    /// <summary>
    /// 权限项总数保持基线 43：
    /// 原 21 项 ABP 内置（身份 / 租户 / 设置 / 功能）+ 任务调度 8 项 +
    /// 平台新增自定义 14 项（审计日志 1、安全日志 1、声明类型 4、后台作业队列 3、组织架构 5），
    /// 防止未评估地误增 / 误删权限定义。
    /// </summary>
    [TestMethod]
    public async Task Permission_Items_Total_Should_Match_Frozen_Baseline()
    {
        var permissions = await _permissionAppService.GetAsync(PermissionProviders.Role, "admin");

        Assert.IsNotNull(permissions, "IPermissionAppService.GetAsync 不应返回 null。");

        var totalCount = permissions.Groups.Sum(g => g.Permissions.Count);
        Assert.AreEqual(
            43,
            totalCount,
            $"可见权限项总数应为 43（任务调度 8 项 + 平台自定义 14 项），实际为 {totalCount}。");
    }

    /// <summary>
    /// Admin 分组应完整定义平台自定义权限（菜单级 + 按钮级），且内置 admin 角色默认全部获授，
    /// 保证升级后的宿主库无需手工勾选即可使用新增页面。
    /// </summary>
    [TestMethod]
    public async Task Admin_Group_Permissions_Should_Be_Defined_And_Granted_To_Admin_Role()
    {
        var expected = new[]
        {
            AdminPermissions.AuditLogs,
            AdminPermissions.SecurityLogs,
            AdminPermissions.ClaimTypes,
            AdminPermissions.ClaimTypeActions.Create,
            AdminPermissions.ClaimTypeActions.Update,
            AdminPermissions.ClaimTypeActions.Delete,
            AdminPermissions.BackgroundJobs,
            AdminPermissions.BackgroundJobActions.Retry,
            AdminPermissions.BackgroundJobActions.Delete,
            AdminPermissions.OrganizationUnits,
            AdminPermissions.OrganizationUnitActions.Create,
            AdminPermissions.OrganizationUnitActions.Update,
            AdminPermissions.OrganizationUnitActions.Delete,
            AdminPermissions.OrganizationUnitActions.ManageMembers,
            AdminPermissions.Scheduler,
            AdminPermissions.SchedulerActions.Create,
            AdminPermissions.SchedulerActions.Update,
            AdminPermissions.SchedulerActions.Delete,
            AdminPermissions.SchedulerActions.Toggle,
            AdminPermissions.SchedulerActions.RunOnce,
            AdminPermissions.SchedulerActions.ViewLogs,
            AdminPermissions.SchedulerActions.ClearLogs,
        };

        var permissions = await _permissionAppService.GetAsync(PermissionProviders.Role, "admin");
        var adminGroup = permissions.Groups.FirstOrDefault(g => g.Name == AdminPermissions.GroupName);
        Assert.IsNotNull(adminGroup, $"应存在权限分组 '{AdminPermissions.GroupName}'。");

        var byName = adminGroup.Permissions.ToDictionary(p => p.Name);
        foreach (var name in expected)
        {
            Assert.IsTrue(byName.ContainsKey(name), $"Admin 分组应定义权限 '{name}'。");
            Assert.IsTrue(byName[name].IsGranted, $"内置 admin 角色应默认拥有权限 '{name}'。");
        }

        // 子权限的 ParentName 应指向所属顶级权限（权限树才能正确挂在父节点下）
        Assert.AreEqual(AdminPermissions.ClaimTypes, byName[AdminPermissions.ClaimTypeActions.Create].ParentName);
        Assert.AreEqual(AdminPermissions.BackgroundJobs, byName[AdminPermissions.BackgroundJobActions.Retry].ParentName);
        Assert.AreEqual(AdminPermissions.OrganizationUnits, byName[AdminPermissions.OrganizationUnitActions.ManageMembers].ParentName);
    }

    /// <summary>设置定义可解析：应能取到 ABP 内建设置定义，且集合非空。</summary>
    [TestMethod]
    public async Task Setting_Definitions_Should_Be_Resolvable()
    {
        var definitions = await _settingDefinitionManager.GetAllAsync();

        Assert.IsNotNull(definitions, "设置定义集合不应为 null。");
        Assert.IsTrue(
            definitions.Any(),
            "设置定义集合不应为空（ABP 内建模块应注册若干设置定义）。");
    }

    /// <summary>租户应用服务可查询：GetListAsync 返回非 null 的分页结果。</summary>
    [TestMethod]
    public async Task Tenant_AppService_GetListAsync_Should_Return_Result()
    {
        var result = await _tenantAppService.GetListAsync(new GetTenantsInput
        {
            MaxResultCount = 10
        });

        Assert.IsNotNull(result, "GetListAsync 的返回结果不应为 null。");
        Assert.IsNotNull(result.Items, "GetListAsync 的 Items 不应为 null。");
    }

    /// <summary>
    /// 依赖注入健全性：核心服务应可从容器解析（回归位：防止模块依赖被破坏导致启动失败）。
    /// </summary>
    [TestMethod]
    public void Core_Services_Should_Be_Resolvable_From_Container()
    {
        Assert.IsNotNull(_permissionDefinitionManager, "IPermissionDefinitionManager 应从容器解析。");
        Assert.IsNotNull(_permissionAppService, "IPermissionAppService 应从容器解析。");
        Assert.IsNotNull(_settingDefinitionManager, "ISettingDefinitionManager 应从容器解析。");
        Assert.IsNotNull(_tenantAppService, "ITenantAppService 应从容器解析。");
    }

    /// <summary>
    /// 唯一测试库隔离：本次运行的数据库名应带有 AdminTest_ 前缀（可重复运行的隔离保证）。
    /// </summary>
    [TestMethod]
    public void Test_Database_Name_Should_Be_Isolated_Per_Run()
    {
        Assert.IsTrue(
            AdminTestModule.TestDatabaseName.StartsWith("AdminTest_"),
            "测试库名应以 'AdminTest_' 前缀开头。");
        Assert.IsTrue(
            AdminTestModule.TestConnectionString.Contains(AdminTestModule.TestDatabaseName),
            "测试连接字符串应指向本次运行的唯一库名。");
    }
}
