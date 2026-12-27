using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Admin.Jobs;
using Admin.Permissions;
using Admin.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Volo.Abp.AspNetCore.Mvc;
using Volo.Abp.Authorization.Permissions;

namespace Admin.Web.Areas.Admin.Controllers;

/// <summary>
/// 定时任务（自建页面，替代 Quartz 官方 Dashboard）：
/// 任务配置持久化在 AppJobConfigs 表，执行日志持久化在 AppJobLogs 表。
/// GET 渲染页面 / 提供表格数据 / 提供独立表单页，POST 一律为 AJAX 提交；
/// 新增与编辑以 iframe 弹层 + 独立表单页完成，执行日志以 iframe 弹窗查看。
/// </summary>
[Area("Admin")]
[Authorize(AdminPermissions.Scheduler)]
public class JobsController : AbpController
{
    private readonly IJobAppService _jobAppService;
    private readonly IPermissionChecker _permissionChecker;

    public JobsController(IJobAppService jobAppService, IPermissionChecker permissionChecker)
    {
        _jobAppService = jobAppService;
        _permissionChecker = permissionChecker;
    }

    /// <summary>任务列表页。</summary>
    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var model = new JobIndexViewModel
        {
            CanCreate = await _permissionChecker.IsGrantedAsync(AdminPermissions.SchedulerActions.Create),
            CanUpdate = await _permissionChecker.IsGrantedAsync(AdminPermissions.SchedulerActions.Update),
            CanDelete = await _permissionChecker.IsGrantedAsync(AdminPermissions.SchedulerActions.Delete),
            CanToggle = await _permissionChecker.IsGrantedAsync(AdminPermissions.SchedulerActions.Toggle),
            CanRunOnce = await _permissionChecker.IsGrantedAsync(AdminPermissions.SchedulerActions.RunOnce),
            CanViewLogs = await _permissionChecker.IsGrantedAsync(AdminPermissions.SchedulerActions.ViewLogs)
        };

        return View(model);
    }

    /// <summary>分页查询任务配置（layui table 数据源）。</summary>
    [HttpGet]
    public async Task<LayuiResult> GetList([FromQuery] string? filter = null, [FromQuery] int page = 1, [FromQuery] int limit = 10)
    {
        var result = await _jobAppService.GetListAsync(new GetJobConfigsInput
        {
            Filter = filter,
            SkipCount = (Math.Max(page, 1) - 1) * limit,
            MaxResultCount = limit
        });

        return LayuiResult.OkTable(result.TotalCount, result.Items);
    }

    /// <summary>新增任务表单页。</summary>
    [HttpGet]
    [Authorize(AdminPermissions.SchedulerActions.Create)]
    public async Task<IActionResult> Create()
    {
        return View(await _jobAppService.GetCreateFormAsync());
    }

    /// <summary>编辑任务表单页（任务名称 / 分组只读）。</summary>
    [HttpGet]
    [Authorize(AdminPermissions.SchedulerActions.Update)]
    public async Task<IActionResult> Edit(Guid id)
    {
        var form = await _jobAppService.GetEditFormAsync(id);

        if (form is null)
        {
            return View("ErrorPage", "任务不存在，可能已被删除，请刷新列表");
        }

        return View(form);
    }

    /// <summary>新增任务。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(AdminPermissions.SchedulerActions.Create)]
    public async Task<LayuiResult> Create(CreateJobConfigInput input)
    {
        if (!ModelState.IsValid)
        {
            return LayuiResult.Error(FirstModelError());
        }

        await _jobAppService.CreateAsync(input);

        return LayuiResult.Ok("任务创建成功");
    }

    /// <summary>编辑任务（显示名称 / 作业类型 / Cron / 说明 / 状态）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(AdminPermissions.SchedulerActions.Update)]
    public async Task<LayuiResult> Update(UpdateJobConfigInput input)
    {
        if (!ModelState.IsValid)
        {
            return LayuiResult.Error(FirstModelError());
        }

        await _jobAppService.UpdateAsync(input);

        return LayuiResult.Ok("任务已更新");
    }

    /// <summary>删除任务（同时删除执行日志并从调度器移除）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(AdminPermissions.SchedulerActions.Delete)]
    public async Task<LayuiResult> Delete(Guid id)
    {
        if (id == Guid.Empty)
        {
            return LayuiResult.Error("请先选中要删除的任务");
        }

        var count = await _jobAppService.DeleteAsync(new DeleteJobConfigsInput
        {
            Ids = new List<Guid> { id }
        });

        return LayuiResult.Ok(count == 1 ? "任务已删除" : $"已删除 {count} 个任务");
    }

    /// <summary>批量删除任务（ids 为逗号分隔的主键串）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(AdminPermissions.SchedulerActions.Delete)]
    public async Task<LayuiResult> BatchDelete(string? ids)
    {
        var idList = ParseIds(ids);

        if (idList.Count == 0)
        {
            return LayuiResult.Error("请先勾选要删除的任务");
        }

        var count = await _jobAppService.DeleteAsync(new DeleteJobConfigsInput { Ids = idList });

        return LayuiResult.Ok(count == 1 ? "任务已删除" : $"已删除 {count} 个任务");
    }

    /// <summary>批量启动（启用后重新注册进调度器）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(AdminPermissions.SchedulerActions.Toggle)]
    public Task<LayuiResult> BatchEnable(string? ids) => SetEnabledAsync(ids, true);

    /// <summary>批量暂停（停用后从调度器移除）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(AdminPermissions.SchedulerActions.Toggle)]
    public Task<LayuiResult> BatchPause(string? ids) => SetEnabledAsync(ids, false);

    /// <summary>立即执行一次（不影响原有 Cron 计划，执行结果写入日志表）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(AdminPermissions.SchedulerActions.RunOnce)]
    public async Task<LayuiResult> RunOnce(Guid id)
    {
        if (id == Guid.Empty)
        {
            return LayuiResult.Error("请先选中要执行的任务");
        }

        await _jobAppService.RunOnceAsync(id);

        return LayuiResult.Ok("已触发执行，稍后可查看执行日志");
    }

    /// <summary>执行日志弹窗页（iframe 加载），固定展示当前任务的日志。</summary>
    [HttpGet]
    [Authorize(AdminPermissions.SchedulerActions.ViewLogs)]
    public async Task<IActionResult> Logs(Guid id)
    {
        var form = await _jobAppService.GetEditFormAsync(id);

        if (form is null)
        {
            return View("ErrorPage", "任务不存在，可能已被删除，请刷新列表");
        }

        return View(new JobLogsViewModel
        {
            Config = form,
            CanClearLogs = await _permissionChecker.IsGrantedAsync(AdminPermissions.SchedulerActions.ClearLogs)
        });
    }

    /// <summary>分页查询执行日志（layui table 数据源）。</summary>
    [HttpGet]
    [Authorize(AdminPermissions.SchedulerActions.ViewLogs)]
    public async Task<LayuiResult> GetLogList(
        [FromQuery] Guid? jobConfigId = null,
        [FromQuery] string? status = null,
        [FromQuery] int page = 1,
        [FromQuery] int limit = 10)
    {
        var result = await _jobAppService.GetLogListAsync(new GetJobLogsInput
        {
            JobConfigId = jobConfigId,
            Status = ParseStatus(status),
            SkipCount = (Math.Max(page, 1) - 1) * limit,
            MaxResultCount = limit
        });

        return LayuiResult.OkTable(result.TotalCount, result.Items);
    }

    /// <summary>清空执行日志（jobConfigId 为空表示清空全部日志）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    [Authorize(AdminPermissions.SchedulerActions.ClearLogs)]
    public async Task<LayuiResult> ClearLogs(Guid? jobConfigId = null)
    {
        var count = await _jobAppService.ClearLogsAsync(jobConfigId);

        return LayuiResult.Ok(count == 0 ? "没有可清空的日志" : $"已清空 {count} 条执行日志");
    }

    private async Task<LayuiResult> SetEnabledAsync(string? ids, bool isEnabled)
    {
        var idList = ParseIds(ids);

        if (idList.Count == 0)
        {
            return LayuiResult.Error("请先勾选要操作的任务");
        }

        var count = await _jobAppService.SetEnabledAsync(new SetJobConfigEnabledInput
        {
            Ids = idList,
            IsEnabled = isEnabled
        });

        if (count == 0)
        {
            return LayuiResult.Ok(isEnabled ? "所选任务均已处于启用状态" : "所选任务均已处于暂停状态");
        }

        return LayuiResult.Ok(isEnabled ? $"已启动 {count} 个任务" : $"已暂停 {count} 个任务");
    }

    private string FirstModelError()
    {
        var error = ModelState.Values
            .SelectMany(x => x.Errors)
            .Select(x => x.ErrorMessage)
            .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x));

        return string.IsNullOrWhiteSpace(error) ? "提交的数据不合法" : error;
    }

    private static List<Guid> ParseIds(string? ids)
    {
        return (ids ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(s => Guid.TryParse(s, out var g) ? g : (Guid?)null)
            .Where(g => g.HasValue)
            .Select(g => g!.Value)
            .ToList();
    }

    /// <summary>状态以枚举名称传参（Running / Success / Failed / Cancelled），空串或无法识别的值当作「全部」。</summary>
    private static JobLogStatus? ParseStatus(string? value) =>
        Enum.TryParse<JobLogStatus>(value, ignoreCase: true, out var status) ? status : null;
}
