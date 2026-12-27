using Admin.Permissions;
using Admin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Authorization.Permissions;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Linq;

namespace Admin.Web.Areas.Admin.Controllers;

/// <summary>
/// 后台作业队列管理（管理线）。
/// ABP 社区版 BackgroundJobs 模块把排队/重试/放弃中的作业落库到 AbpBackgroundJobs 表
/// （BackgroundJobRecord 实体），但社区版不提供任何管理界面；这里按「自研薄层 + 仓储直调」范式补齐：
/// 分页筛选（作业名模糊 / 状态）、重试与删除。
/// 为什么直接改库而不是走 IBackgroundJobClient：客户端抽象只面向「新入队」作业，
/// 队列里已存在记录的重试/移除没有现成 API，而 worker 的拾取查询读的就是这张表，
/// 直接修改记录字段即可改变拾取行为。
/// 仓储选择：IBackgroundJobRepository 只有 GetWaitingListAsync 等专用方法，没有分页筛选，
/// 故注入标准仓储 IRepository&lt;BackgroundJobRecord, Guid&gt; 直查（EF Core 模块已注册默认仓储）。
/// 鉴权：平台自定义的 Admin.BackgroundJobs 及其按钮级子权限（重试 / 删除）。
/// </summary>
[Area("Admin")]
[Authorize(AdminPermissions.BackgroundJobs)]
public class BackgroundJobsController : AbpController
{
    private readonly IRepository<BackgroundJobRecord, Guid> _jobRepository;
    private readonly IAsyncQueryableExecuter _asyncExecuter;
    private readonly IPermissionChecker _permissionChecker;

    public BackgroundJobsController(
        IRepository<BackgroundJobRecord, Guid> jobRepository,
        IAsyncQueryableExecuter asyncExecuter,
        IPermissionChecker permissionChecker)
    {
        _jobRepository = jobRepository;
        _asyncExecuter = asyncExecuter;
        _permissionChecker = permissionChecker;
    }

    /// <summary>作业队列列表页。</summary>
    public async Task<IActionResult> Index()
    {
        return View(new BackgroundJobIndexViewModel
        {
            CanRetry = await _permissionChecker.IsGrantedAsync(AdminPermissions.BackgroundJobActions.Retry),
            CanDelete = await _permissionChecker.IsGrantedAsync(AdminPermissions.BackgroundJobActions.Delete)
        });
    }

    /// <summary>
    /// 分页查询（layui table 数据源；筛选：作业名模糊 / 待执行-已放弃状态）。
    /// 注意必须 [FromQuery]：否则路由值 action="GetList" 会污染同名筛选属性（参见 SecurityLogsController 的坑）。
    /// </summary>
    [HttpGet]
    public async Task<LayuiResult> GetList([FromQuery] BackgroundJobQueryInput input)
    {
        var jobName = Normalize(input.JobName);
        var isAbandoned = ParseState(input.IsAbandoned);

        var skipCount = (Math.Max(input.Page, 1) - 1) * input.Limit;

        var queryable = await _jobRepository.GetQueryableAsync();

        var query = queryable
            .WhereIf(jobName != null, x => x.JobName.Contains(jobName!))
            .WhereIf(isAbandoned.HasValue, x => x.IsAbandoned == isAbandoned!.Value);

        // IBackgroundJobRepository 没有带排序的分页 API，标准仓储配合 AsyncExecuter
        // 在服务端组装 LINQ（排序：最新的作业排前面，与队列「即将拾取」的直觉一致）
        var totalCount = await _asyncExecuter.CountAsync(query);

        var items = await _asyncExecuter.ToListAsync(
            query.OrderByDescending(x => x.CreationTime)
                 .Skip(skipCount)
                 .Take(input.Limit));

        var rows = items.Select(x => new BackgroundJobListDto
        {
            Id = x.Id,
            JobName = x.JobName,
            JobArgs = x.JobArgs,
            TryCount = x.TryCount,
            CreationTime = x.CreationTime,
            NextTryTime = x.NextTryTime,
            LastTryTime = x.LastTryTime,
            IsAbandoned = x.IsAbandoned
        }).ToList();

        return LayuiResult.OkTable(totalCount, rows);
    }

    /// <summary>
    /// 重试：清零重试计数、恢复非放弃状态、把下次执行时间拨到现在，
    /// 让 worker 在下一轮轮询时按「待执行」条件重新拾取。
    /// </summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(AdminPermissions.BackgroundJobActions.Retry)]
    public async Task<LayuiResult> Retry(Guid id)
    {
        var job = await _jobRepository.GetAsync(id);

        job.TryCount = 0;
        job.IsAbandoned = false;
        job.NextTryTime = Clock.Now;

        await _jobRepository.UpdateAsync(job);

        return LayuiResult.Ok("作业已放回队列，等待 worker 重新执行");
    }

    /// <summary>删除：把作业记录从队列移除，worker 不再拾取（正在执行中的该次执行不受影响）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(AdminPermissions.BackgroundJobActions.Delete)]
    public async Task<LayuiResult> Delete(Guid id)
    {
        var job = await _jobRepository.GetAsync(id);

        await _jobRepository.DeleteAsync(job);

        return LayuiResult.Ok("作业已从队列移除");
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>状态下拉值（""/false/true）解析为三态；无效值视为「全部」。</summary>
    private static bool? ParseState(string? value) =>
        bool.TryParse(value, out var flag) ? flag : null;
}
