using System;
using System.Collections.Generic;

namespace Admin.Web.Models;

/// <summary>
/// 用户详情（只读弹层）。字段取自 IdentityUserDto，不直接引用 ABP DTO 以便视图自由排版。
/// </summary>
public class UserDetailDto
{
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
}
