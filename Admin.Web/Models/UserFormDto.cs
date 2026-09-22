using System;
using System.Collections.Generic;

namespace Admin.Web.Models;

/// <summary>
/// 新增 / 编辑用户的表单模型（iframe 表单页专用）。
/// </summary>
public class UserFormDto
{
    /// <summary>为空表示新增。</summary>
    public Guid? Id { get; set; }

    public bool IsEdit => Id.HasValue && Id.Value != Guid.Empty;

    public string UserName { get; set; } = string.Empty;

    public string? Name { get; set; }

    public string? Surname { get; set; }

    public string? Email { get; set; }

    public string? PhoneNumber { get; set; }

    public bool IsActive { get; set; } = true;

    public bool LockoutEnabled { get; set; } = true;

    /// <summary>全部可分配角色，勾选状态由是否在当前用户的角色列表中决定。</summary>
    public List<RoleOptionDto> Roles { get; set; } = new();
}

/// <summary>表单里的一个角色多选项。</summary>
public class RoleOptionDto
{
    public string Name { get; set; } = string.Empty;

    public bool IsAssigned { get; set; }
}
