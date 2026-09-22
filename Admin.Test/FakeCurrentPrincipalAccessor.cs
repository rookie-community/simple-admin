using System.Collections.Generic;
using System.Security.Claims;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Security.Claims;

namespace Admin.Test;

/// <summary>
/// 测试用当前用户访问器：以固定的 admin 身份替换默认的 <see cref="ThreadCurrentPrincipalAccessor"/>，
/// 使受 <c>[Authorize]</c> 保护的应用服务（如 ITenantAppService）在测试中可被调用。
///
/// <see cref="DependencyAttribute"/> 的 ReplaceServices = true 会让 ABP 用本实现替换默认实现。
/// </summary>
[Dependency(ReplaceServices = true)]
public class FakeCurrentPrincipalAccessor : ThreadCurrentPrincipalAccessor
{
    protected override ClaimsPrincipal GetClaimsPrincipal()
    {
        return GetPrincipal();
    }

    private static ClaimsPrincipal GetPrincipal()
    {
        return new ClaimsPrincipal(
            new ClaimsIdentity(
                new List<Claim>
                {
                    new(AbpClaimTypes.UserId, "2e701e62-0953-4dd3-910b-dc6cc93ccb0d"),
                    new(AbpClaimTypes.UserName, "admin"),
                    new(AbpClaimTypes.Name, "admin"),
                    new(AbpClaimTypes.Email, "admin@abp.io"),
                    new(AbpClaimTypes.Role, "admin")
                },
                "TestAuthenticationType")
        );
    }
}
