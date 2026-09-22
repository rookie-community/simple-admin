using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Admin.Jobs;
using Admin.Web.Models;

namespace Admin.Web.Areas.Admin.Controllers;

/// <summary>
/// 定时任务（Quartz）。
/// 列表读取运行中的作业与触发器，支持新增、编辑（改 Cron 与说明）、暂停 / 恢复、立即执行一次与删除；
/// 新增与编辑都以 iframe 弹层 + 独立表单页完成。
/// </summary>
[Area("Admin")]
[Authorize]
public class JobsController : AdminAreaController
{
    private readonly IJobAppService _jobAppService;

    public JobsController(
        IJobAppService jobAppService,
        ILoggerFactory loggerFactory)
        : base(loggerFactory)
    {
        _jobAppService = jobAppService;
    }

    public Task<IActionResult> Index()
    {
        return ExecuteViewAsync(async () =>
        {
            var types = await _jobAppService.GetTypesAsync();

            var model = new JobIndexViewModel
            {
                JobTypes = types.Select(ToOption).ToList()
            };

            return View(model);
        });
    }

    /// <summary>全部作业与触发器（数量少，不分页）。</summary>
    [HttpGet]
    public Task<IActionResult> GetList()
    {
        return ExecuteAsync(async () =>
        {
            var jobs = await _jobAppService.GetListAsync();

            return LayuiResult.OkTable(jobs.Count, jobs);
        });
    }

    /// <summary>新增任务表单页。</summary>
    [HttpGet]
    public Task<IActionResult> Create()
    {
        return ExecuteViewAsync(async () =>
        {
            var types = await _jobAppService.GetTypesAsync();
            var first = types.FirstOrDefault();

            var model = new JobFormDto
            {
                Group = ScheduledJobSeeder.DefaultGroup,
                JobTypeName = first?.TypeName,
                CronExpression = first?.DefaultCron,
                JobTypes = types.Select(ToOption).ToList()
            };

            return View("Form", model);
        });
    }

    /// <summary>编辑任务表单页（只能改 Cron 与说明）。</summary>
    [HttpGet]
    public Task<IActionResult> Edit(string name, string? group = null)
    {
        return ExecuteViewAsync(async () =>
        {
            var jobs = await _jobAppService.GetListAsync();

            var job = jobs.FirstOrDefault(x =>
                          string.Equals(x.Name, name, StringComparison.Ordinal) && x.Group == ResolveGroup(group))
                      ?? jobs.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.Ordinal));

            if (job is null)
            {
                return ErrorView("任务不存在，可能已被其它会话删除，请刷新列表");
            }

            var model = new JobFormDto
            {
                Name = job.Name,
                Group = job.Group,
                JobTypeName = job.JobTypeName,
                CronExpression = job.CronExpression,
                Description = job.Description,
                JobTypes = (await _jobAppService.GetTypesAsync()).Select(ToOption).ToList()
            };

            return View("Form", model);
        });
    }

    /// <summary>任务详情（只读弹层）。</summary>
    [HttpGet]
    public Task<IActionResult> Detail(string name, string? group = null)
    {
        return ExecuteViewAsync(async () =>
        {
            var jobs = await _jobAppService.GetListAsync();

            var job = jobs.FirstOrDefault(x =>
                          string.Equals(x.Name, name, StringComparison.Ordinal) && x.Group == ResolveGroup(group))
                      ?? jobs.FirstOrDefault(x => string.Equals(x.Name, name, StringComparison.Ordinal));

            if (job is null)
            {
                return ErrorView("任务不存在，可能已被其它会话删除，请刷新列表");
            }

            return View(job);
        });
    }

    /// <summary>新增任务。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public Task<IActionResult> Create(JobSaveInput input)
    {
        return ExecuteAsync(async () =>
        {
            if (string.IsNullOrWhiteSpace(input.JobTypeName))
            {
                return LayuiResult.Error("请选择作业类型");
            }

            await _jobAppService.CreateAsync(new CreateJobInput
            {
                Name = input.Name,
                Group = input.Group,
                JobTypeName = input.JobTypeName,
                CronExpression = input.CronExpression,
                Description = input.Description
            });

            return LayuiResult.Ok("任务创建成功");
        });
    }

    /// <summary>编辑任务（改 Cron 与说明）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public Task<IActionResult> Update(JobSaveInput input)
    {
        return ExecuteAsync(async () =>
        {
            await _jobAppService.UpdateAsync(new UpdateJobInput
            {
                Name = input.Name,
                Group = input.Group,
                CronExpression = input.CronExpression,
                Description = input.Description
            });

            return LayuiResult.Ok("任务已更新");
        });
    }

    /// <summary>暂停任务。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public Task<IActionResult> Pause(JobActionInput input)
    {
        return ExecuteAsync(async () =>
        {
            await _jobAppService.PauseAsync(new JobKeyInput { Name = input.Name, Group = input.Group });

            return LayuiResult.Ok("任务已暂停");
        });
    }

    /// <summary>恢复任务。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public Task<IActionResult> Resume(JobActionInput input)
    {
        return ExecuteAsync(async () =>
        {
            await _jobAppService.ResumeAsync(new JobKeyInput { Name = input.Name, Group = input.Group });

            return LayuiResult.Ok("任务已恢复");
        });
    }

    /// <summary>立即执行一次。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public Task<IActionResult> TriggerNow(JobActionInput input)
    {
        return ExecuteAsync(async () =>
        {
            await _jobAppService.TriggerNowAsync(new JobKeyInput { Name = input.Name, Group = input.Group });

            return LayuiResult.Ok("已触发一次执行，稍后可在日志中查看结果");
        });
    }

    /// <summary>删除任务（连带删除它的触发器）。</summary>
    [HttpPost]
    [IgnoreAntiforgeryToken]
    public Task<IActionResult> Delete(JobActionInput input)
    {
        return ExecuteAsync(async () =>
        {
            await _jobAppService.DeleteAsync(new JobKeyInput { Name = input.Name, Group = input.Group });

            return LayuiResult.Ok("任务已删除");
        });
    }

    private static string ResolveGroup(string? group) =>
        string.IsNullOrWhiteSpace(group) ? ScheduledJobSeeder.DefaultGroup : group.Trim();

    private static JobTypeOptionDto ToOption(JobTypeDto dto) => new()
    {
        TypeName = dto.TypeName,
        DisplayName = dto.DisplayName,
        Description = dto.Description,
        DefaultCron = dto.DefaultCron
    };

    /// <summary>表单页需要直接展示错误提示（如任务已被删除）</summary>
    private IActionResult ErrorView(string message) => View("ErrorPage", message);
}
