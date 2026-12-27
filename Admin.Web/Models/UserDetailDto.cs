using Admin.Security;

namespace Admin.Web.Models;

/// <summary>
/// 用户详情（只读弹层）。字段取自 IdentityUserDto，不直接引用 ABP DTO 以便视图自由排版。
/// </summary>
public class UserDetailDto
{
    /// <summary>当前登录用户是否具备 Users.Update（决定详情页安全设置里的写操作按钮是否展示）。</summary>
    public bool CanUpdate { get; set; }

    public Guid Id { get; set; }

    public string UserName { get; set; } = string.Empty;

    public string? Name { get; set; }

    public string? Surname { get; set; }

    public string? Email { get; set; }

    public bool EmailConfirmed { get; set; }

    public string? PhoneNumber { get; set; }

    public bool PhoneNumberConfirmed { get; set; }

    public bool IsActive { get; set; }

    public bool LockoutEnabled { get; set; }

    public int AccessFailedCount { get; set; }

    public DateTimeOffset? LockoutEnd { get; set; }

    public DateTimeOffset? LastPasswordChangeTime { get; set; }

    public DateTime CreationTime { get; set; }

    public DateTime? LastModificationTime { get; set; }

    /// <summary>已分配的角色名。</summary>
    public List<string> RoleNames { get; set; } = new();

    /// <summary>安全扩展信息（声明 / 外部登录 / 会话 / 组织单元 / 锁定与两步验证状态）。</summary>
    public AdminUserSecurityInfoDto Security { get; set; } = new();
}
