namespace Admin.Web.Models;

/// <summary>
/// 声明类型管理（管理线）视图模型。
/// 数据来源：IdentityClaimTypeManager + IIdentityClaimTypeRepository（社区版 Volo.Abp.Identity.Domain 内建，
/// 社区版不含 IIdentityClaimTypeAppService —— Pro 能力，架构裁决走「自研薄层 + 仓储直调」）。
/// 鉴权：使用平台自定义的 Admin.ClaimTypes 及其按钮级子权限。
/// </summary>
public class ClaimTypeIndexViewModel
{
    /// <summary>是否可新增（对应 Admin.ClaimTypes.Create）。</summary>
    public bool CanCreate { get; set; }

    /// <summary>是否可编辑（对应 Admin.ClaimTypes.Update）。</summary>
    public bool CanUpdate { get; set; }

    /// <summary>是否可删除（对应 Admin.ClaimTypes.Delete）。</summary>
    public bool CanDelete { get; set; }
}

/// <summary>声明类型列表行。</summary>
public class ClaimTypeListDto
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public bool Required { get; set; }

    public bool IsStatic { get; set; }

    public string? ValueType { get; set; }

    public string? Description { get; set; }
}

/// <summary>声明类型表单（iframe 弹层）。</summary>
public class ClaimTypeFormDto
{
    public Guid? Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public bool Required { get; set; }

    public bool IsStatic { get; set; }

    public string? ValueType { get; set; } = "String";

    public string? Regex { get; set; }

    public string? RegexDescription { get; set; }

    public string? Description { get; set; }

    /// <summary>编辑态回显的并发令牌。</summary>
    public string ConcurrencyStamp { get; set; } = string.Empty;
}

/// <summary>声明类型保存输入。</summary>
public class ClaimTypeSaveInput
{
    public Guid? Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public bool Required { get; set; }

    public string? ValueType { get; set; }

    public string? Regex { get; set; }

    public string? RegexDescription { get; set; }

    public string? Description { get; set; }

    public string ConcurrencyStamp { get; set; } = string.Empty;
}

/// <summary>声明类型列表查询输入。</summary>
public class ClaimTypeQueryInput
{
    public int Page { get; set; } = 1;

    public int Limit { get; set; } = 10;

    public string? Filter { get; set; }
}
