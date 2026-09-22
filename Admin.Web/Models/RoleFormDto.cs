using System;

namespace Admin.Web.Models;

/// <summary>
/// 新增 / 编辑角色的表单模型（iframe 表单页专用）。
/// </summary>
public class RoleFormDto
{
    /// <summary>为空表示新增。</summary>
    public Guid? Id { get; set; }

    public bool IsEdit => Id.HasValue && Id.Value != Guid.Empty;

    public string Name { get; set; } = string.Empty;

    public bool IsDefault { get; set; }

    public bool IsPublic { get; set; } = true;

    /// <summary>内置（静态）角色不允许改名，表单里只读展示。</summary>
    public bool IsStatic { get; set; }

    /// <summary>编辑时回传，用于并发校验。</summary>
    public string? ConcurrencyStamp { get; set; }
}

/// <summary>角色详情（只读弹层）。</summary>
public class RoleDetailDto
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public bool IsDefault { get; set; }

    public bool IsPublic { get; set; }

    public bool IsStatic { get; set; }

    public DateTime CreationTime { get; set; }

    public string? ConcurrencyStamp { get; set; }
}
