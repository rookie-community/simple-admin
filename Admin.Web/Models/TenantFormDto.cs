namespace Admin.Web.Models;

/// <summary>
/// 新增 / 编辑租户的表单模型（iframe 表单页专用）。
/// </summary>
public class TenantFormDto
{
    /// <summary>为空表示新增。</summary>
    public Guid? Id { get; set; }

    public bool IsEdit => Id.HasValue && Id.Value != Guid.Empty;

    public string Name { get; set; } = string.Empty;

    /// <summary>编辑时回传，用于并发校验。</summary>
    public string? ConcurrencyStamp { get; set; }
}

/// <summary>租户详情（只读弹层）。</summary>
public class TenantDetailDto
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>是否已配置独立数据库连接串；true 时页面上回显连接串（管理员才可见）。</summary>
    public bool HasConnectionString { get; set; }

    /// <summary>默认连接串；未配置或无权查看时为 null。</summary>
    public string? ConnectionString { get; set; }

    public string? ConcurrencyStamp { get; set; }
}

/// <summary>连接串配置表单页（iframe 表单页专用）的模型。</summary>
public class TenantConnectionStringFormDto
{
    public Guid Id { get; set; }

    /// <summary>租户名称，仅用于页面提示。</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>当前默认连接串；为空表示该租户使用共享数据库。</summary>
    public string? ConnectionString { get; set; }
}
