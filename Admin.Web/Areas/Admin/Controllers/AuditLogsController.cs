using Admin.Permissions;
using Admin.AuditLogs;
using Admin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Net;
using Volo.Abp.AspNetCore.Mvc;

namespace Admin.Web.Areas.Admin.Controllers;

/// <summary>
/// 审计日志。
/// 列表页按时间 / 操作人 / 地址 / 方法 / 状态码 / 耗时筛选，行内的「查看详情」以 iframe 弹层打开只读详情页。
/// </summary>
[Area("Admin")]
[Authorize(AdminPermissions.AuditLogs)]
public class AuditLogsController : AbpController
{
    private readonly IAuditLogAppService _auditLogAppService;

    public AuditLogsController(IAuditLogAppService auditLogAppService)
    {
        _auditLogAppService = auditLogAppService;
    }

    public IActionResult Index()
    {
        return View();
    }

    /// <summary>分页查询审计日志。</summary>
    [HttpGet]
    public async Task<LayuiResult> GetList(AuditLogQueryInput input)
    {
        var result = await _auditLogAppService.GetListAsync(new GetAuditLogListInput
        {
            StartTime = input.StartTime,
            EndTime = input.EndTime,
            UserName = Normalize(input.UserName),
            Url = Normalize(input.Url),
            HttpMethod = Normalize(input.HttpMethod),
            HttpStatusCode = input.HttpStatusCode > 0 ? (HttpStatusCode)input.HttpStatusCode : null,
            MinDuration = input.MinDuration > 0 ? input.MinDuration : null,
            HasException = ParseHasException(input.HasException),
            Sorting = BuildSorting(input.Field, input.Order),
            SkipCount = (Math.Max(input.Page, 1) - 1) * input.Limit,
            MaxResultCount = input.Limit
        });

        return LayuiResult.OkTable(result.TotalCount, result.Items);
    }

    /// <summary>日志详情（只读弹层）。</summary>
    [HttpGet]
    public async Task<IActionResult> Detail(Guid id)
    {
        var auditLog = await _auditLogAppService.GetDetailAsync(id);

        return View(auditLog);
    }

    private static string? Normalize(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>all / 空 = 不限；true = 仅异常；false = 仅正常。</summary>
    private static bool? ParseHasException(string? value)
    {
        return value switch
        {
            "true" => true,
            "false" => false,
            _ => null
        };
    }

    private static readonly Dictionary<string, string> SortFields = new(StringComparer.OrdinalIgnoreCase)
    {
        ["userName"] = "UserName",
        ["executionTime"] = "ExecutionTime",
        ["executionDuration"] = "ExecutionDuration",
        ["httpStatusCode"] = "HttpStatusCode",
        ["url"] = "Url",
    };

    private static string? BuildSorting(string? field, string? order)
    {
        if (string.IsNullOrWhiteSpace(field) || !SortFields.TryGetValue(field, out var column))
        {
            return null;
        }

        var direction = string.Equals(order, "desc", StringComparison.OrdinalIgnoreCase) ? "DESC" : "ASC";
        return $"{column} {direction}";
    }
}
