namespace Admin.Web.Models;

/// <summary>安全日志列表行。</summary>
public class SecurityLogListDto
{
    public Guid Id { get; set; }

    public DateTime CreationTime { get; set; }

    public string? Identity { get; set; }

    public string? Action { get; set; }

    public string? UserName { get; set; }

    public string? ClientId { get; set; }

    public string? ClientIpAddress { get; set; }

    public string? TenantName { get; set; }

    public string? CorrelationId { get; set; }
}

/// <summary>安全日志详情（只读弹层）。</summary>
public class SecurityLogDetailDto
{
    public Guid Id { get; set; }

    public DateTime CreationTime { get; set; }

    public string? Identity { get; set; }

    public string? Action { get; set; }

    public string? UserName { get; set; }

    public Guid? UserId { get; set; }

    public string? TenantName { get; set; }

    public string? ClientId { get; set; }

    public string? ClientIpAddress { get; set; }

    public string? CorrelationId { get; set; }
}

/// <summary>安全日志列表查询输入。</summary>
public class SecurityLogQueryInput
{
    public int Page { get; set; } = 1;

    public int Limit { get; set; } = 10;

    public string? UserName { get; set; }

    public string? Identity { get; set; }

    public string? Action { get; set; }

    public string? StartTime { get; set; }

    public string? EndTime { get; set; }
}
