using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Identity;
using Volo.Abp.Validation;

namespace Admin.Test.Users;

/// <summary>
/// 用户模块集成测试：真实读写数据库。
/// 覆盖：新建 → 按 Id / 用户名查回 → 改字段持久化；
/// 以及 NickName 扩展属性（ObjectExtensionManager 注册，stringLength ≤ 32、非必填）的两条边界。
///
/// 注：扩展属性在本项目中由 ObjectExtensionManager 注册于 IdentityUser 的 ExtraProperties JSON 列，
/// 因此读写均通过 DTO / 实体的 ExtraProperties 字典进行。
/// </summary>
[TestClass]
public class UserIntegrationTests : AdminTestBase
{
    private readonly IIdentityUserAppService _userAppService;
    private readonly IIdentityUserRepository _userRepository;

    public UserIntegrationTests()
    {
        _userAppService = GetRequiredService<IIdentityUserAppService>();
        _userRepository = GetRequiredService<IIdentityUserRepository>();
    }

    private static string Unique(string prefix) => $"{prefix}_{Guid.NewGuid():N}";

    private const string StrongPassword = "1q2w3E*AbcX";

    private static string? ReadNickName(System.Collections.Generic.IDictionary<string, object?> extra) =>
        extra.TryGetValue("NickName", out var v) ? v?.ToString() : null;

    /// <summary>
    /// 新建用户 → 按 Id 查回 → 按规范化用户名从仓储直读（确认真实落库）→ 断言字段一致 → 清理。
    /// </summary>
    [TestMethod]
    public async Task User_Should_Create_ReadBack_ById_And_ByUserName()
    {
        var userName = Unique("itest_user");
        var email = $"{userName}@example.com";

        var createDto = new IdentityUserCreateDto
        {
            UserName = userName,
            Name = "Test",
            Surname = "User",
            Email = email,
            Password = StrongPassword,
            RoleNames = Array.Empty<string>()
        };
        // NickName 扩展属性（非必填）。注意长度须 ≤ 32，否则被 StringLength 校验拒绝。
        var nickName = "nick_" + Guid.NewGuid().ToString("N").Substring(0, 6);
        createDto.ExtraProperties["NickName"] = nickName;

        var created = await _userAppService.CreateAsync(createDto);

        Assert.IsNotNull(created, "新建用户不应返回 null。");
        Assert.AreNotEqual(Guid.Empty, created.Id, "新建用户应有非空 Id。");
        Assert.AreEqual(userName, created.UserName);

        // 按 Id 查回（应用服务层）
        var byId = await _userAppService.GetAsync(created.Id);
        Assert.IsNotNull(byId, "按 Id 应能查回新建用户。");
        Assert.AreEqual(userName, byId.UserName);
        Assert.AreEqual(nickName, ReadNickName(byId.ExtraProperties),
            "扩展属性 NickName 应随用户一并回读。");

        // 按用户名从仓储直读（证明真实落库，而非仅内存对象）
        var fromDb = await _userRepository.FindByNormalizedUserNameAsync(userName.ToUpperInvariant());
        Assert.IsNotNull(fromDb, "库中应能按规范化用户名查到该用户（真实读写数据库）。");
        Assert.AreEqual(email, fromDb!.Email, "库内邮箱应与写入一致。");
        Assert.AreEqual(nickName, ReadNickName(fromDb.ExtraProperties),
            "库内 ExtraProperties 应保留 NickName。");

        // 清理
        await _userAppService.DeleteAsync(created.Id);
    }

    /// <summary>
    /// 字段修改持久化：改 Email/Name → 应用服务读回 + 仓储直读均反映新值。
    /// </summary>
    [TestMethod]
    public async Task User_Should_Persist_Field_Changes()
    {
        var userName = Unique("itest_upd");
        var created = await _userAppService.CreateAsync(new IdentityUserCreateDto
        {
            UserName = userName,
            Email = $"{userName}@example.com",
            Password = StrongPassword,
            RoleNames = Array.Empty<string>()
        });

        var newEmail = $"{userName}_changed@example.com";
        var updateDto = new IdentityUserUpdateDto
        {
            UserName = created.UserName,
            Email = newEmail,
            Name = "ChangedName",
            Surname = created.Surname,
            Password = StrongPassword,
            ConcurrencyStamp = created.ConcurrencyStamp,
            RoleNames = Array.Empty<string>()
        };

        var updated = await _userAppService.UpdateAsync(created.Id, updateDto);
        Assert.AreEqual("ChangedName", updated.Name, "应用服务层读回应反映新 Name。");
        Assert.AreEqual(newEmail, updated.Email, "应用服务层读回应反映新 Email。");

        // 仓储直读确认持久化
        var fromDb = await _userRepository.GetAsync(created.Id);
        Assert.AreEqual("ChangedName", fromDb.Name, "库内 Name 应已更新。");
        Assert.AreEqual(newEmail, fromDb.Email, "库内 Email 应已更新。");

        // 清理
        await _userAppService.DeleteAsync(created.Id);
    }

    /// <summary>
    /// NickName 非必填：不传 NickName 也能成功建用户，回读为空。
    /// </summary>
    [TestMethod]
    public async Task User_Should_Be_Creatable_Without_NickName()
    {
        var userName = Unique("itest_nonick");
        var created = await _userAppService.CreateAsync(new IdentityUserCreateDto
        {
            UserName = userName,
            Email = $"{userName}@example.com",
            Password = StrongPassword,
            RoleNames = Array.Empty<string>()
            // 故意不设置 NickName
        });

        Assert.IsNotNull(created, "不传 NickName 也应能创建用户。");

        var byId = await _userAppService.GetAsync(created.Id);
        Assert.IsTrue(string.IsNullOrEmpty(ReadNickName(byId.ExtraProperties)),
            "未传 NickName 时回读应为空。");

        // 库内确认
        var fromDb = await _userRepository.GetAsync(created.Id);
        Assert.IsTrue(string.IsNullOrEmpty(ReadNickName(fromDb.ExtraProperties)),
            "库内 NickName 应为空。");

        await _userAppService.DeleteAsync(created.Id);
    }

    /// <summary>
    /// NickName 长度校验：超过 32 字符应被校验拒绝（StringLength(32)）。
    /// </summary>
    [TestMethod]
    public async Task User_Should_Reject_NickName_Exceeding_32_Chars()
    {
        var userName = Unique("itest_longnick");
        var createDto = new IdentityUserCreateDto
        {
            UserName = userName,
            Email = $"{userName}@example.com",
            Password = StrongPassword,
            RoleNames = Array.Empty<string>()
        };
        // 33 字符，超长
        createDto.ExtraProperties["NickName"] = new string('a', 33);

        // 扩展属性上的 StringLengthAttribute 由 ABP 校验拦截器在写入路径上触发
        AbpValidationException? captured = null;
        try
        {
            await _userAppService.CreateAsync(createDto);
        }
        catch (AbpValidationException ex)
        {
            captured = ex;
        }

        Assert.IsNotNull(captured, "超过 32 字符的 NickName 应被校验拒绝（抛出 AbpValidationException）。");
    }
}
