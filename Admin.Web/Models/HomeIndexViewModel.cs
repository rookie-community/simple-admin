using Volo.Abp.UI.Navigation;

namespace Admin.Web.Models;

/// <summary>
/// 工作台外壳页（Home/Index，layuiadmin 外壳）的视图模型。
/// </summary>
public class HomeIndexViewModel
{
    /// <summary>左侧菜单（原 Index 页直接以 ApplicationMenu 作为模型，改为整体视图模型后挂在这里）。</summary>
    public ApplicationMenu Menu { get; set; } = default!;

    /// <summary>顶栏右上角显示的当前登录用户名。</summary>
    public string UserName { get; set; } = string.Empty;

    /// <summary>租户切换器信息；仅在宿主侧且具备租户管理权限时可用。</summary>
    public TenantSwitchViewModel TenantSwitch { get; set; } = new();
}

/// <summary>
/// 租户切换器（外壳头部）的模型。
/// </summary>
public class TenantSwitchViewModel
{
    /// <summary>是否渲染切换器：宿主侧（CurrentTenant.Id == null）且具备 TenantManagementPermissions.Tenants.Default。</summary>
    public bool CanSwitch { get; set; }

    /// <summary>当前租户名；null 表示处于宿主侧。</summary>
    public string? CurrentTenantName { get; set; }

    /// <summary>可切换的租户列表（仅 CanSwitch 时填充）。</summary>
    public List<TenantSwitchItemDto> Tenants { get; set; } = new();
}

/// <summary>切换器下拉中的一项。</summary>
public class TenantSwitchItemDto
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;
}
