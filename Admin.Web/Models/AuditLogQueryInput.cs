using System;

namespace Admin.Web.Models;

/// <summary>
/// 审计日志列表查询条件，字段名对齐 layui table 的默认分页 / 排序参数。
/// </summary>
public class AuditLogQueryInput
{
    /// <summary>操作人用户名（模糊匹配）。</summary>
    public string? UserName { get; set; }

    /// <summary>请求地址（模糊匹配）。</summary>
    public string? Url { get; set; }

    /// <summary>HTTP 方法：GET / POST / PUT / DELETE。</summary>
    public string? HttpMethod { get; set; }

    /// <summary>HTTP 状态码；0 表示不限。</summary>
    public int HttpStatusCode { get; set; }

    /// <summary>是否只看产生了异常的请求（all / true / false）。</summary>
    public string? HasException { get; set; }

    public DateTime? StartTime { get; set; }

    public DateTime? EndTime { get; set; }

    /// <summary>最小执行耗时（毫秒），用于捞出慢请求。</summary>
    public int MinDuration { get; set; }

    public string? Field { get; set; }

    public string? Order { get; set; }

    public int Page { get; set; } = 1;

    public int Limit { get; set; } = 10;
}
