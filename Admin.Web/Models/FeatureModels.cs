namespace Admin.Web.Models;

/// <summary>功能管理列表页视图模型（租户列表为数据源，授权走 iframe 弹层）。</summary>
public class FeatureIndexViewModel
{
    /// <summary>当前会话是否可管理功能授权（控制器已按 ManageHostFeatures 整页把关，页面保持 true）。</summary>
    public bool CanManage { get; set; } = true;
}

/// <summary>功能授权弹层（GrantForm）视图模型：分组树 + 各 Feature 当前值。</summary>
public class FeatureGrantViewModel
{
    /// <summary>被授权租户 Id。</summary>
    public Guid TenantId { get; set; }

    /// <summary>被授权租户名（弹层标题用）。</summary>
    public string TenantName { get; set; } = string.Empty;

    /// <summary>Feature 分组树（来自 IFeatureAppService.GetAsync("T", tenantId)）。</summary>
    public List<Volo.Abp.FeatureManagement.FeatureGroupDto> Groups { get; set; } = new();
}

/// <summary>功能授权保存输入（POST 体：租户 Id + 功能项列表）。</summary>
public class FeatureGrantSaveInput
{
    public Guid TenantId { get; set; }

    public List<FeatureGrantItem> Features { get; set; } = new();
}

/// <summary>单个功能项的授权输入：Name + 开关布尔（映射为 UpdateFeatureDto.Value 的 "true"/"false"）。</summary>
public class FeatureGrantItem
{
    public string Name { get; set; } = string.Empty;

    public bool IsSelected { get; set; }
}
