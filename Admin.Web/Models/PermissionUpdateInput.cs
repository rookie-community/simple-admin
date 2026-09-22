using System.Collections.Generic;

namespace Admin.Web.Models;

/// <summary>
/// 权限配置的提交输入。
/// 页面为树上的每个权限渲染一个 <c>Permissions[i].Name</c> 与 <c>Permissions[i].IsGranted</c>，
/// 因此提交的是「全量 + 显式状态」：未勾选的权限会以 false 明确提交，服务端才能真正回收授权。
/// </summary>
public class PermissionUpdateInput
{
    /// <summary>主体类型：R（角色）/ U（用户）。</summary>
    public string? ProviderName { get; set; }

    /// <summary>主体标识：角色名或用户名。</summary>
    public string? ProviderKey { get; set; }

    public List<PermissionGrantItem> Permissions { get; set; } = new();
}

/// <summary>单个权限的授权状态。</summary>
public class PermissionGrantItem
{
    public string Name { get; set; } = string.Empty;

    public bool IsGranted { get; set; }
}
