using Admin.Security;
using Microsoft.AspNetCore.Identity;
using Volo.Abp;
using Volo.Abp.Identity;
using Volo.Abp.Uow;

namespace Admin.Test.Security;

/// <summary>
/// 管理端用户安全服务（IAdminUserSecurityAppService）集成测试：真实读写数据库。
/// 覆盖：解锁 / 重置两步验证 / 外部登录解绑 / 自定义声明整体覆盖 / 组织单元归属 / 会话注销。
/// </summary>
[TestClass]
public class UserSecurityAppServiceTests : AdminTestBase
{
    private readonly IIdentityUserAppService _userAppService;
    private readonly IAdminUserSecurityAppService _userSecurity;
    private readonly IdentityUserManager _userManager;
    private readonly OrganizationUnitManager _organizationUnitManager;
    private readonly IOrganizationUnitRepository _organizationUnitRepository;
    private readonly IIdentitySessionRepository _sessionRepository;
    private readonly IUnitOfWorkManager _unitOfWorkManager;

    private const string StrongPassword = "1q2w3E*AbcX";

    public UserSecurityAppServiceTests()
    {
        _userAppService = GetRequiredService<IIdentityUserAppService>();
        _userSecurity = GetRequiredService<IAdminUserSecurityAppService>();
        _userManager = GetRequiredService<IdentityUserManager>();
        _organizationUnitManager = GetRequiredService<OrganizationUnitManager>();
        _organizationUnitRepository = GetRequiredService<IOrganizationUnitRepository>();
        _sessionRepository = GetRequiredService<IIdentitySessionRepository>();
        _unitOfWorkManager = GetRequiredService<IUnitOfWorkManager>();
    }

    private async Task<IdentityUserDto> CreateUserAsync(string prefix)
    {
        var userName = $"{prefix}_{Guid.NewGuid():N}";
        return await _userAppService.CreateAsync(new IdentityUserCreateDto
        {
            UserName = userName,
            Email = $"{userName}@example.com",
            Password = StrongPassword,
            RoleNames = Array.Empty<string>()
        });
    }

    [TestMethod]
    public async Task Unlock_Should_Clear_Lockout_And_AccessFailedCount()
    {
        var user = await CreateUserAsync("itest_lock");
        try
        {
            // 直接调用 IdentityUserManager 需要显式工作单元
            IdentityResult prepareResult;
            using (var uow = _unitOfWorkManager.Begin())
            {
                var entity = await _userManager.GetByIdAsync(user.Id);
                prepareResult = await _userManager.SetLockoutEnabledAsync(entity, true);
                if (prepareResult.Succeeded)
                {
                    prepareResult = await _userManager.AccessFailedAsync(entity);
                }
                if (prepareResult.Succeeded)
                {
                    prepareResult = await _userManager.SetLockoutEndDateAsync(entity, DateTimeOffset.UtcNow.AddMinutes(30));
                }
                await uow.CompleteAsync();
            }
            Assert.IsTrue(prepareResult.Succeeded, "准备阶段设置锁定状态应成功：" + string.Join("；", prepareResult.Errors.Select(e => e.Description)));

            var locked = await _userSecurity.GetAsync(user.Id);
            Assert.IsTrue(locked.IsLockedOut, "设置未来的 LockoutEnd 后应处于锁定状态。");
            Assert.IsTrue(locked.AccessFailedCount > 0, "失败次数应大于 0。");

            await _userSecurity.UnlockAsync(new AdminUserSecurityActionInput { UserId = user.Id });

            var unlocked = await _userSecurity.GetAsync(user.Id);
            Assert.IsFalse(unlocked.IsLockedOut, "解锁后不应处于锁定状态。");
            Assert.IsNull(unlocked.LockoutEnd, "解锁后 LockoutEnd 应被清空。");
            Assert.AreEqual(0, unlocked.AccessFailedCount, "解锁后失败次数应清零。");
        }
        finally
        {
            await _userAppService.DeleteAsync(user.Id);
        }
    }

    [TestMethod]
    public async Task ResetTwoFactor_Should_Disable_And_Clear_AuthenticatorKey()
    {
        var user = await CreateUserAsync("itest_2fa");
        try
        {
            IdentityResult prepareResult;
            using (var uow = _unitOfWorkManager.Begin())
            {
                var entity = await _userManager.GetByIdAsync(user.Id);
                prepareResult = await _userManager.ResetAuthenticatorKeyAsync(entity);
                if (prepareResult.Succeeded)
                {
                    prepareResult = await _userManager.SetTwoFactorEnabledAsync(entity, true);
                }
                await uow.CompleteAsync();
            }
            Assert.IsTrue(prepareResult.Succeeded, "准备阶段启用两步验证应成功：" + string.Join("；", prepareResult.Errors.Select(e => e.Description)));

            var before = await _userSecurity.GetAsync(user.Id);
            Assert.IsTrue(before.TwoFactorEnabled, "准备阶段应已启用两步验证。");
            string? keyBefore;
            using (var uow = _unitOfWorkManager.Begin())
            {
                keyBefore = await _userManager.GetAuthenticatorKeyAsync(await _userManager.GetByIdAsync(user.Id));
                await uow.CompleteAsync();
            }
            Assert.IsFalse(string.IsNullOrEmpty(keyBefore), "准备阶段应已生成认证器密钥。");

            await _userSecurity.ResetTwoFactorAsync(new AdminUserSecurityActionInput { UserId = user.Id });

            var after = await _userSecurity.GetAsync(user.Id);
            Assert.IsFalse(after.TwoFactorEnabled, "重置后两步验证应关闭。");

            string? keyAfter;
            using (var uow = _unitOfWorkManager.Begin())
            {
                keyAfter = await _userManager.GetAuthenticatorKeyAsync(await _userManager.GetByIdAsync(user.Id));
                await uow.CompleteAsync();
            }
            Assert.IsFalse(string.IsNullOrEmpty(keyAfter), "重置后应生成新的认证器密钥（原密钥作废）。");
            Assert.AreNotEqual(keyBefore, keyAfter, "重置后认证器密钥应与旧密钥不同。");
        }
        finally
        {
            await _userAppService.DeleteAsync(user.Id);
        }
    }

    [TestMethod]
    public async Task RemoveLogin_Should_Delete_External_Login()
    {
        var user = await CreateUserAsync("itest_login");
        try
        {
            var providerKey = "key_" + Guid.NewGuid().ToString("N");
            IdentityResult addLoginResult;
            using (var uow = _unitOfWorkManager.Begin())
            {
                var entity = await _userManager.GetByIdAsync(user.Id);
                addLoginResult = await _userManager.AddLoginAsync(entity, new UserLoginInfo("Google", providerKey, "Google"));
                await uow.CompleteAsync();
            }
            Assert.IsTrue(addLoginResult.Succeeded, "准备阶段添加外部登录应成功。");

            var withLogin = await _userSecurity.GetAsync(user.Id);
            Assert.AreEqual(1, withLogin.Logins.Count);
            Assert.AreEqual("Google", withLogin.Logins[0].LoginProvider);

            await _userSecurity.RemoveLoginAsync(new AdminUserRemoveLoginInput
            {
                UserId = user.Id,
                LoginProvider = "Google",
                ProviderKey = providerKey
            });

            var after = await _userSecurity.GetAsync(user.Id);
            Assert.AreEqual(0, after.Logins.Count, "解绑后外部登录列表应为空。");
        }
        finally
        {
            await _userAppService.DeleteAsync(user.Id);
        }
    }

    [TestMethod]
    public async Task UpdateClaims_Should_Replace_All_Claims()
    {
        var user = await CreateUserAsync("itest_claim");
        try
        {
            await _userSecurity.UpdateClaimsAsync(new AdminUserUpdateClaimsInput
            {
                UserId = user.Id,
                Claims = new List<AdminUserClaimDto>
                {
                    new() { Type = "itest_type_a", Value = "1" },
                    new() { Type = "itest_type_b", Value = "2" }
                }
            });

            var info = await _userSecurity.GetAsync(user.Id);
            Assert.AreEqual(2, info.Claims.Count, "应写入 2 条声明。");
            Assert.IsTrue(info.Claims.Any(x => x.Type == "itest_type_a" && x.Value == "1"));
            Assert.IsTrue(info.Claims.Any(x => x.Type == "itest_type_b" && x.Value == "2"));

            // 整体覆盖：旧的应被移除
            await _userSecurity.UpdateClaimsAsync(new AdminUserUpdateClaimsInput
            {
                UserId = user.Id,
                Claims = new List<AdminUserClaimDto>
                {
                    new() { Type = "itest_type_c", Value = "3" }
                }
            });

            var replaced = await _userSecurity.GetAsync(user.Id);
            Assert.AreEqual(1, replaced.Claims.Count, "整体覆盖后应只剩 1 条声明。");
            Assert.AreEqual("itest_type_c", replaced.Claims[0].Type);
        }
        finally
        {
            await _userAppService.DeleteAsync(user.Id);
        }
    }

    /// <summary>
    /// 组织单元根节点编码由「当前最大编码 + 1」计算，并发创建/删除会相互竞争；
    /// 标记为不并行执行，避免与既有组织单元测试在方法级并行下偶发并发冲突。
    /// </summary>
    [TestMethod]
    [DoNotParallelize]
    public async Task UpdateOrganizationUnits_Should_Set_User_Membership()
    {
        var user = await CreateUserAsync("itest_ou");
        var ouId = Guid.NewGuid();
        var displayName = "itest_ou_" + Guid.NewGuid().ToString("N")[..8];
        var organizationUnit = new OrganizationUnit(ouId, displayName);
        await _organizationUnitManager.CreateAsync(organizationUnit);

        try
        {
            await _userSecurity.UpdateOrganizationUnitsAsync(new AdminUserUpdateOrganizationUnitsInput
            {
                UserId = user.Id,
                OrganizationUnitIds = new List<Guid> { ouId }
            });

            var info = await _userSecurity.GetAsync(user.Id);
            Assert.AreEqual(1, info.OrganizationUnits.Count, "用户应归属 1 个组织单元。");
            Assert.AreEqual(ouId, info.OrganizationUnits[0].Id);
            Assert.IsTrue(info.AllOrganizationUnits.Any(x => x.Id == ouId), "全部组织单元列表应包含新建的单元。");

            // 传空集合应清空归属
            await _userSecurity.UpdateOrganizationUnitsAsync(new AdminUserUpdateOrganizationUnitsInput
            {
                UserId = user.Id,
                OrganizationUnitIds = new List<Guid>()
            });

            var cleared = await _userSecurity.GetAsync(user.Id);
            Assert.AreEqual(0, cleared.OrganizationUnits.Count, "传入空集合后应清空归属。");
        }
        finally
        {
            await _userAppService.DeleteAsync(user.Id);
            var toDelete = await _organizationUnitRepository.FindAsync(ouId);
            if (toDelete != null)
            {
                await _organizationUnitManager.DeleteAsync(toDelete.Id);
            }
        }
    }

    [TestMethod]
    public async Task RevokeSession_Should_Delete_Only_Target_User_Session()
    {
        var user = await CreateUserAsync("itest_sess");
        var otherUser = await CreateUserAsync("itest_sess2");
        var sessionId = Guid.NewGuid().ToString();
        var session = new IdentitySession(
            Guid.NewGuid(), sessionId, "Web", "itest-device", user.Id, null, "Admin_App", "127.0.0.1", DateTime.Now);

        await _sessionRepository.InsertAsync(session, autoSave: true);

        try
        {
            var info = await _userSecurity.GetAsync(user.Id);
            Assert.IsTrue(info.Sessions.Any(x => x.SessionId == sessionId), "用户安全信息应包含该会话。");

            // 用户不匹配时拒绝注销
            await Assert.ThrowsAsync<UserFriendlyException>(async () =>
            {
                await _userSecurity.RevokeSessionAsync(new AdminUserSessionActionInput
                {
                    UserId = otherUser.Id,
                    SessionId = sessionId
                });
            });

            await _userSecurity.RevokeSessionAsync(new AdminUserSessionActionInput
            {
                UserId = user.Id,
                SessionId = sessionId
            });

            var after = await _userSecurity.GetAsync(user.Id);
            Assert.IsFalse(after.Sessions.Any(x => x.SessionId == sessionId), "会话应被删除。");
        }
        finally
        {
            await _userAppService.DeleteAsync(user.Id);
            await _userAppService.DeleteAsync(otherUser.Id);
        }
    }

    [TestMethod]
    public async Task RevokeAllSessions_Should_Delete_All_Sessions_Of_User()
    {
        var user = await CreateUserAsync("itest_sessall");
        var firstSessionId = Guid.NewGuid().ToString();
        var secondSessionId = Guid.NewGuid().ToString();

        await _sessionRepository.InsertAsync(new IdentitySession(
            Guid.NewGuid(), firstSessionId, "Web", "itest-device-1", user.Id, null, "Admin_App", "127.0.0.1", DateTime.Now), autoSave: true);
        await _sessionRepository.InsertAsync(new IdentitySession(
            Guid.NewGuid(), secondSessionId, "Mobile", "itest-device-2", user.Id, null, "Admin_App", "127.0.0.2", DateTime.Now), autoSave: true);

        try
        {
            await _userSecurity.RevokeAllSessionsAsync(new AdminUserSecurityActionInput { UserId = user.Id });

            var info = await _userSecurity.GetAsync(user.Id);
            Assert.AreEqual(0, info.Sessions.Count, "全部会话应被删除。");
        }
        finally
        {
            await _userAppService.DeleteAsync(user.Id);
        }
    }
}
