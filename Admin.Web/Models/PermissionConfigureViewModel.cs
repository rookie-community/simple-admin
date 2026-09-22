using System.Collections.Generic;
using Admin.Permissions;

namespace Admin.Web.Models;

/// <summary>权限配置页（权限树）视图模型。</summary>
public class PermissionConfigureViewModel
{
    public string ProviderName { get; set; } = PermissionProviders.Role;

    public string ProviderKey { get; set; } = string.Empty;

    /// <summary>权限属主名称（角色名 / 用户名），用于标题与提示。</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>可配置权限总数（不含分组标题行），用于页头提示。</summary>
    public int PermissionCount { get; set; }

    /// <summary>其中由其它主体继承而来、本主体无法回收的权限数。</summary>
    public int InheritedCount { get; set; }

    /// <summary>真正可变更（会参与提交）的权限数；为 0 时页面提示应改为「没有可变更的权限项」。</summary>
    public int SubmittableCount { get; set; }

    /// <summary>
    /// 权限树按展示顺序平铺后的结果。
    /// 平铺而不是在视图里递归渲染，是为了让每个权限项都有一个稳定的顺序下标，
    /// 从而生成 Permissions[0..n].Name / .IsGranted 这样能被 ASP.NET Core 正确绑定到 List 的名值对。
    /// </summary>
    public List<PermissionRowViewModel> Rows { get; set; } = new();
}

/// <summary>权限树平铺后的一行。</summary>
public class PermissionRowViewModel
{
    /// <summary>0 表示分组标题行，1 及以上表示权限节点的缩进层级。</summary>
    public int Depth { get; set; }

    /// <summary>是否为分组标题行（只做展示，不参与提交）。</summary>
    public bool IsGroup => Depth == 0;

    /// <summary>权限名，也是提交时使用的 key；分组行为空。</summary>
    public string Name { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    /// <summary>
    /// 提交下标；-1 表示该行不参与提交（分组标题行、继承项、无权管理的项）。
    /// 参与提交的行由控制器从 0 起连续编号。
    /// </summary>
    public int Index { get; set; } = -1;

    public bool IsGranted { get; set; }

    /// <summary>当前登录用户是否有权改动该权限；无权时复选框只读，且不参与提交。</summary>
    public bool IsEditable { get; set; } = true;

    /// <summary>
    /// 该权限不是由当前主体显式授予，而是从别处继承来的（最典型：用户通过所属角色获得）。
    /// 这类权限无法在当前主体上回收，因此只读展示，且不参与提交，
    /// 否则每次保存都会给主体写入一批毫无意义的显式授权记录。
    /// </summary>
    public bool IsInherited { get; set; }

    /// <summary>继承来源的可读描述，如「角色 admin」，用于只读项的悬浮提示。</summary>
    public string GrantedBy { get; set; } = string.Empty;

    /// <summary>分组标题行上用它标记该组下所有权限是否已全选。</summary>
    public bool IsGroupFullyGranted { get; set; }
}

/// <summary>权限树上的一个节点：分组是根，权限是子节点（控制器内部用于组装，不直接给视图）。</summary>
public class PermissionNodeViewModel
{
    /// <summary>权限名，也是提交时使用的 key；分组节点用 "group:XXX" 形式，不会被提交。</summary>
    public string Name { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public bool IsGranted { get; set; }

    /// <summary>当前登录用户是否有权改动该权限（无权时勾选框禁用）。</summary>
    public bool IsEditable { get; set; } = true;

    /// <summary>见 <see cref="PermissionRowViewModel.IsInherited"/>。</summary>
    public bool IsInherited { get; set; }

    /// <summary>继承来源的可读描述，如「角色 admin」。</summary>
    public string GrantedBy { get; set; } = string.Empty;

    public List<PermissionNodeViewModel> Children { get; set; } = new();
}
