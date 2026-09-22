using System;
using System.Collections.Generic;

namespace Admin.Web.Models;

/// <summary>
/// 新增 / 编辑机构的表单模型（iframe 表单页专用）。
/// </summary>
public class OrganizationUnitFormDto
{
    /// <summary>为空表示新增。</summary>
    public Guid? Id { get; set; }

    public bool IsEdit => Id.HasValue && Id.Value != Guid.Empty;

    public string DisplayName { get; set; } = string.Empty;

    /// <summary>上级机构；null 表示顶级机构。</summary>
    public Guid? ParentId { get; set; }

    /// <summary>可选上级机构树（编辑时已排除自身及其子孙）。</summary>
    public List<OrganizationUnitOptionDto> Options { get; set; } = new();

    /// <summary>新增时的默认上级（左侧树上选中的节点），仅在表单未显式给 ParentId 时生效。</summary>
    public Guid? DefaultParentId { get; set; }
}

/// <summary>上级机构下拉树的一个节点，Children 为下级机构。</summary>
public class OrganizationUnitOptionDto
{
    public Guid Id { get; set; }

    public string DisplayName { get; set; } = string.Empty;

    /// <summary>下级机构，供前端渲染树形选择框。</summary>
    public List<OrganizationUnitOptionDto> Children { get; set; } = new();
}

/// <summary>
/// 「添加成员 / 角色」选择器页面（iframe 表单页）的模型。
/// </summary>
public class OrganizationUnitPickerFormDto
{
    public Guid OrganizationUnitId { get; set; }

    /// <summary>机构名称，仅用于页面提示。</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>选择内容：users（成员）/ roles（角色）。</summary>
    public string Mode { get; set; } = OrganizationUnitPickerMode.Users;

    public List<PickerItemDto> Items { get; set; } = new();
}

/// <summary>选择器的两种模式。</summary>
public static class OrganizationUnitPickerMode
{
    public const string Users = "users";

    public const string Roles = "roles";

    public static string GetTitle(string mode) => mode == Roles ? "角色" : "成员";
}

/// <summary>选择器中的候选项。</summary>
public class PickerItemDto
{
    public Guid Id { get; set; }

    /// <summary>主标题（用户名 / 角色名）。</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>副标题（姓名 · 邮箱 / 角色类型）。</summary>
    public string? SubTitle { get; set; }

    /// <summary>是否处于不可选状态（如已停用的帐号）。</summary>
    public bool IsDisabled { get; set; }
}
