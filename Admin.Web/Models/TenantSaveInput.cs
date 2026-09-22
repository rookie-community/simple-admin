namespace Admin.Web.Models;

/// <summary>
/// 新增 / 编辑租户的表单输入（Web 层专用）。
/// </summary>
public class TenantSaveInput
{
    /// <summary>为空表示新增，否则为待更新租户的 Id。</summary>
    public Guid? Id { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>编辑时用于乐观并发控制，新增时无需提供。</summary>
    public string? ConcurrencyStamp { get; set; }
}

/// <summary>修改租户默认数据库连接串的输入（Web 层专用）。</summary>
public class TenantConnectionStringSaveInput
{
    public Guid Id { get; set; }

    /// <summary>目标连接串；为空表示删除（回到共享库）。</summary>
    public string? ConnectionString { get; set; }
}
