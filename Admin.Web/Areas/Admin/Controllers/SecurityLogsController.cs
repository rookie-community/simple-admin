using Admin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Identity;

namespace Admin.Web.Areas.Admin.Controllers;

/// <summary>
/// 安全日志管理（管理线）。
/// 社区版不含 IIdentitySecurityLogAppService（Pro 能力），按架构裁决走「自研薄层 + 仓储直调」：
/// 直调 IIdentitySecurityLogRepository 做分页筛选与详情读取。
/// 鉴权：复用 IdentityPermissions.Users.Default（零新增权限定义）。
/// </summary>
[Area("Admin")]
[Authorize(IdentityPermissions.Users.Default)]
public class SecurityLogsController : AdminAreaController
{
    private readonly IIdentitySecurityLogRepository _securityLogRepository;

    public SecurityLogsController(
        IIdentitySecurityLogRepository securityLogRepository,
        ILoggerFactory loggerFactory)
        : base(loggerFactory)
    {
        _securityLogRepository = securityLogRepository;
    }

    /// <summary>安全日志列表页。</summary>
    public IActionResult Index()
    {
        return View(new SecurityLogIndexViewModel());
    }

    /// <summary>
    /// 分页查询（layui table 数据源；筛选：时间区间/用户名/Identity/Action）。
    /// 注意必须 [FromQuery]：Action 属性若允许路由绑定，会把路由值 action="GetList"
    /// 绑进筛选条件，导致恒为空结果。
    /// </summary>
    [HttpGet]
    public Task<IActionResult> GetList([FromQuery] SecurityLogQueryInput input)
    {
        return ExecuteAsync(async () =>
        {
            var startTime = ParseTime(input.StartTime);
            var endTime = ParseTime(input.EndTime);
            var userName = Normalize(input.UserName);
            var identity = Normalize(input.Identity);
            var action = Normalize(input.Action);

            var skipCount = (Math.Max(input.Page, 1) - 1) * input.Limit;

            var items = await _securityLogRepository.GetListAsync(
                sorting: "CreationTime DESC",
                maxResultCount: input.Limit,
                skipCount: skipCount,
                startTime: startTime,
                endTime: endTime,
                userName: userName,
                identity: identity,
                action: action,
                includeDetails: false);

            var totalCount = await _securityLogRepository.GetCountAsync(
                startTime: startTime,
                endTime: endTime,
                userName: userName,
                identity: identity,
                action: action);

            var rows = items.Select(x => new SecurityLogListDto
            {
                Id = x.Id,
                CreationTime = x.CreationTime,
                Identity = x.Identity,
                Action = x.Action,
                UserName = x.UserName,
                ClientId = x.ClientId,
                ClientIpAddress = x.ClientIpAddress,
                TenantName = x.TenantName,
                CorrelationId = x.CorrelationId
            }).ToList();

            return LayuiResult.OkTable(totalCount, rows);
        });
    }

    /// <summary>安全日志详情（只读弹层）。</summary>
    [HttpGet]
    public Task<IActionResult> Detail(Guid id)
    {
        return ExecuteViewAsync(async () =>
        {
            var log = await _securityLogRepository.GetAsync(id);

            return View(new SecurityLogDetailDto
            {
                Id = log.Id,
                CreationTime = log.CreationTime,
                Identity = log.Identity,
                Action = log.Action,
                UserName = log.UserName,
                UserId = log.UserId,
                TenantName = log.TenantName,
                ClientId = log.ClientId,
                ClientIpAddress = log.ClientIpAddress,
                CorrelationId = log.CorrelationId
            });
        });
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>前端时间串（yyyy-MM-dd HH:mm:ss）解析；无效值直接忽略该筛选条件。</summary>
    private static DateTime? ParseTime(string? value)
    {
        return DateTime.TryParse(value, out var time) ? time : null;
    }
}
