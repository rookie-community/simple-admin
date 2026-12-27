using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Admin.Permissions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Logging;
using Quartz;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;

namespace Admin.Jobs;

/// <summary>
/// 定时任务管理（自建页面，替代 Quartz 官方 Dashboard）：
/// 任务配置持久化在 AppJobConfigs 表，执行日志持久化在 AppJobLogs 表；
/// 配置变更落库后同步 Quartz 调度器（调度器使用 RAMJobStore，启动时按配置表全量注册）。
/// </summary>
[Authorize(AdminPermissions.Scheduler)]
public class JobAppService : ApplicationService, IJobAppService
{
    private readonly IRepository<JobConfig, Guid> _jobConfigRepository;
    private readonly IRepository<JobLog, Guid> _jobLogRepository;
    private readonly IGuidGenerator _guidGenerator;
    private readonly QuartzJobScheduler _jobScheduler;

    public JobAppService(
        IRepository<JobConfig, Guid> jobConfigRepository,
        IRepository<JobLog, Guid> jobLogRepository,
        IGuidGenerator guidGenerator,
        QuartzJobScheduler jobScheduler)
    {
        _jobConfigRepository = jobConfigRepository;
        _jobLogRepository = jobLogRepository;
        _guidGenerator = guidGenerator;
        _jobScheduler = jobScheduler;
    }

    public virtual async Task<PagedResultDto<JobConfigDto>> GetListAsync(GetJobConfigsInput input)
    {
        var query = await _jobConfigRepository.GetQueryableAsync();

        if (!string.IsNullOrWhiteSpace(input.Filter))
        {
            var filter = input.Filter.Trim();
            query = query.Where(x => x.JobName.Contains(filter)
                || x.DisplayName.Contains(filter)
                || x.JobType.Contains(filter));
        }

        var totalCount = await AsyncExecuter.LongCountAsync(query);

        var configs = await AsyncExecuter.ToListAsync(
            query.OrderBy(x => x.CreationTime)
                .ThenBy(x => x.JobName)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount));

        var items = new List<JobConfigDto>(configs.Count);

        foreach (var config in configs)
        {
            var nextFireTime = config.IsEnabled
                ? await _jobScheduler.GetNextFireTimeAsync(config.JobName, config.JobGroup)
                : null;
            items.Add(MapToDto(config, nextFireTime));
        }

        return new PagedResultDto<JobConfigDto>(totalCount, items);
    }

    public virtual Task<JobConfigFormDto> GetCreateFormAsync() =>
        Task.FromResult(new JobConfigFormDto
        {
            JobGroup = AdminQuartz.DefaultJobGroup,
            IsEnabled = true,
            JobTypes = GetJobTypeOptions()
        });

    public virtual async Task<JobConfigFormDto?> GetEditFormAsync(Guid id)
    {
        var config = await _jobConfigRepository.FindAsync(id);

        if (config is null)
        {
            return null;
        }

        return new JobConfigFormDto
        {
            Id = config.Id,
            JobName = config.JobName,
            DisplayName = config.DisplayName,
            JobGroup = config.JobGroup,
            JobType = config.JobType,
            CronExpression = config.CronExpression,
            Description = config.Description,
            IsEnabled = config.IsEnabled,
            JobTypes = GetJobTypeOptions()
        };
    }

    [Authorize(AdminPermissions.SchedulerActions.Create)]
    public virtual async Task<JobConfigDto> CreateAsync(CreateJobConfigInput input)
    {
        var jobName = input.JobName.Trim();

        if (await _jobConfigRepository.AnyAsync(x => x.JobName == jobName))
        {
            throw new UserFriendlyException($"任务名称 {jobName} 已存在");
        }

        var jobType = AdminQuartz.ResolveJobTypeRequired(input.JobType);
        var cron = ValidateCron(input.CronExpression);

        var config = new JobConfig(_guidGenerator.Create(), jobName, input.DisplayName.Trim(), jobType.FullName!, cron)
        {
            JobGroup = string.IsNullOrWhiteSpace(input.JobGroup) ? AdminQuartz.DefaultJobGroup : input.JobGroup.Trim(),
            Description = input.Description?.Trim(),
            IsEnabled = input.IsEnabled
        };

        await _jobConfigRepository.InsertAsync(config, autoSave: true);

        await ApplyToSchedulerAsync(config);

        return MapToDto(config);
    }

    [Authorize(AdminPermissions.SchedulerActions.Update)]
    public virtual async Task<JobConfigDto> UpdateAsync(UpdateJobConfigInput input)
    {
        var config = await _jobConfigRepository.FindAsync(input.Id)
            ?? throw new UserFriendlyException("任务不存在或已被删除");

        var jobType = AdminQuartz.ResolveJobTypeRequired(input.JobType);
        var cron = ValidateCron(input.CronExpression);

        config.DisplayName = input.DisplayName.Trim();
        config.JobType = jobType.FullName!;
        config.CronExpression = cron;
        config.Description = input.Description?.Trim();
        config.IsEnabled = input.IsEnabled;

        await _jobConfigRepository.UpdateAsync(config, autoSave: true);

        await ApplyToSchedulerAsync(config);

        var nextFireTime = config.IsEnabled
            ? await _jobScheduler.GetNextFireTimeAsync(config.JobName, config.JobGroup)
            : null;

        return MapToDto(config, nextFireTime);
    }

    [Authorize(AdminPermissions.SchedulerActions.Delete)]
    public virtual async Task<int> DeleteAsync(DeleteJobConfigsInput input)
    {
        var ids = input?.Ids ?? new List<Guid>();

        if (ids.Count == 0)
        {
            throw new UserFriendlyException("请先选中要删除的任务");
        }

        var configs = await _jobConfigRepository.GetListAsync(x => ids.Contains(x.Id));

        if (configs.Count == 0)
        {
            throw new UserFriendlyException("任务不存在或已被删除");
        }

        var jobConfigIds = configs.Select(x => x.Id).ToList();

        // 先删日志再删配置：数据库外键已配置级联删除，这里显式清理保证未同步外键的旧库同样删干净
        await _jobLogRepository.DeleteAsync(x => jobConfigIds.Contains(x.JobConfigId), autoSave: true);
        await _jobConfigRepository.DeleteManyAsync(configs, autoSave: true);

        foreach (var config in configs)
        {
            try
            {
                await _jobScheduler.RemoveAsync(config.JobName, config.JobGroup);
            }
            catch (Exception ex)
            {
                // 配置已删除，调度器移除失败只记录日志，重启后调度器会按配置表重建
                Logger.LogWarning(ex, "从调度器移除任务 {JobName} 失败", config.JobName);
            }
        }

        return configs.Count;
    }

    [Authorize(AdminPermissions.SchedulerActions.Toggle)]
    public virtual async Task<int> SetEnabledAsync(SetJobConfigEnabledInput input)
    {
        var ids = input?.Ids ?? new List<Guid>();

        if (ids.Count == 0)
        {
            throw new UserFriendlyException("请先选中要操作的任务");
        }

        var configs = await _jobConfigRepository.GetListAsync(x => ids.Contains(x.Id));

        if (configs.Count == 0)
        {
            throw new UserFriendlyException("任务不存在或已被删除");
        }

        var isEnabled = input!.IsEnabled;
        var changed = configs.Where(x => x.IsEnabled != isEnabled).ToList();

        if (changed.Count == 0)
        {
            return 0;
        }

        foreach (var config in changed)
        {
            config.IsEnabled = isEnabled;
        }

        await _jobConfigRepository.UpdateManyAsync(changed, autoSave: true);

        foreach (var config in changed)
        {
            try
            {
                await _jobScheduler.ApplyAsync(config);
            }
            catch (Exception ex)
            {
                // 状态已落库，单条同步失败只记录日志，避免影响其余任务的启动 / 暂停
                Logger.LogWarning(ex, "同步任务 {JobName} 到调度器失败", config.JobName);
            }
        }

        return changed.Count;
    }

    [Authorize(AdminPermissions.SchedulerActions.RunOnce)]
    public virtual async Task RunOnceAsync(Guid id)
    {
        var config = await _jobConfigRepository.FindAsync(id)
            ?? throw new UserFriendlyException("任务不存在或已被删除");

        if (!config.IsEnabled)
        {
            throw new UserFriendlyException("任务已停用，启用后才能手动执行");
        }

        try
        {
            await _jobScheduler.RunOnceAsync(config);
        }
        catch (Exception ex) when (ex is not UserFriendlyException)
        {
            throw new UserFriendlyException($"触发执行失败：{ex.Message}");
        }
    }

    public virtual async Task<PagedResultDto<JobLogDto>> GetLogListAsync(GetJobLogsInput input)
    {
        var query = await _jobLogRepository.GetQueryableAsync();

        if (input.JobConfigId.HasValue && input.JobConfigId.Value != Guid.Empty)
        {
            var jobConfigId = input.JobConfigId.Value;
            query = query.Where(x => x.JobConfigId == jobConfigId);
        }

        if (input.Status.HasValue)
        {
            var status = input.Status.Value;
            query = query.Where(x => x.Status == status);
        }

        var totalCount = await AsyncExecuter.LongCountAsync(query);

        var logs = await AsyncExecuter.ToListAsync(
            query.OrderByDescending(x => x.StartTime)
                .ThenByDescending(x => x.CreationTime)
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount));

        // 任务名称与分组来自配置表，按当前页的 JobConfigId 一次查出后补齐
        var configIds = logs.Select(x => x.JobConfigId).Distinct().ToList();
        var configMap = new Dictionary<Guid, JobConfig>();

        if (configIds.Count > 0)
        {
            var configs = await _jobConfigRepository.GetListAsync(x => configIds.Contains(x.Id));
            configMap = configs.ToDictionary(x => x.Id);
        }

        var items = new List<JobLogDto>(logs.Count);

        foreach (var log in logs)
        {
            var dto = new JobLogDto
            {
                Id = log.Id,
                JobConfigId = log.JobConfigId,
                Status = log.Status,
                StartTime = log.StartTime,
                EndTime = log.EndTime,
                DurationMs = log.DurationMs,
                ErrorMessage = log.ErrorMessage,
                CreationTime = log.CreationTime,
                StatusText = FormatLogStatus(log.Status),
                DurationText = log.Status == JobLogStatus.Running ? "—" : $"{log.DurationMs} ms",
                StartTimeText = log.StartTime == default ? "—" : log.StartTime.ToString("yyyy-MM-dd HH:mm:ss"),
                EndTimeText = log.EndTime.HasValue ? log.EndTime.Value.ToString("yyyy-MM-dd HH:mm:ss") : "—"
            };

            if (configMap.TryGetValue(log.JobConfigId, out var config))
            {
                dto.JobName = config.JobName;
                dto.JobGroup = config.JobGroup;
            }

            items.Add(dto);
        }

        return new PagedResultDto<JobLogDto>(totalCount, items);
    }

    [Authorize(AdminPermissions.SchedulerActions.ClearLogs)]
    public virtual async Task<int> ClearLogsAsync(Guid? jobConfigId)
    {
        var query = await _jobLogRepository.GetQueryableAsync();

        if (jobConfigId.HasValue && jobConfigId.Value != Guid.Empty)
        {
            var id = jobConfigId.Value;
            query = query.Where(x => x.JobConfigId == id);
        }

        var count = await AsyncExecuter.LongCountAsync(query);

        if (count == 0)
        {
            return 0;
        }

        if (jobConfigId.HasValue && jobConfigId.Value != Guid.Empty)
        {
            var id = jobConfigId.Value;
            await _jobLogRepository.DeleteAsync(x => x.JobConfigId == id, autoSave: true);
        }
        else
        {
            await _jobLogRepository.DeleteAsync(x => true, autoSave: true);
        }

        return (int)count;
    }

    /// <summary>配置落库后同步调度器；调度器报错时提示用户，配置本身保留（可再次编辑修正）。</summary>
    private async Task ApplyToSchedulerAsync(JobConfig config)
    {
        try
        {
            await _jobScheduler.ApplyAsync(config);
        }
        catch (Exception ex) when (ex is not UserFriendlyException)
        {
            throw new UserFriendlyException($"配置已保存，但同步到调度器失败：{ex.Message}");
        }
    }

    /// <summary>与 Quartz 解析保持同一套规则：Quartz 拒绝的表达式不允许保存。</summary>
    private static string ValidateCron(string cronExpression)
    {
        var cron = cronExpression.Trim();

        try
        {
            CronScheduleBuilder.CronSchedule(cron);
        }
        catch (Exception)
        {
            throw new UserFriendlyException("Cron 表达式不合法，请使用 Quartz 格式，如「0 * * ? * *」表示每分钟执行一次");
        }

        return cron;
    }

    private static IReadOnlyList<JobTypeDto> GetJobTypeOptions() =>
        AdminQuartz.GetJobTypes()
            .Select(x => new JobTypeDto
            {
                Value = x.FullName!,
                DisplayName = AdminQuartz.GetDisplayName(x),
                Description = AdminQuartz.GetDescription(x.FullName),
                DefaultCron = AdminQuartz.GetDefaultCron(x.FullName)
            })
            .ToList();

    private static JobConfigDto MapToDto(JobConfig config, DateTimeOffset? nextFireTime = null)
    {
        var displayName = AdminQuartz.GetDisplayName(AdminQuartz.ResolveJobType(config.JobType));

        return new JobConfigDto
        {
            Id = config.Id,
            JobName = config.JobName,
            DisplayName = config.DisplayName,
            JobGroup = config.JobGroup,
            JobType = config.JobType,
            JobTypeDisplayName = string.IsNullOrEmpty(displayName) ? config.JobType : displayName,
            CronExpression = config.CronExpression,
            Description = config.Description,
            IsEnabled = config.IsEnabled,
            NextFireTime = nextFireTime,
            NextFireTimeText = nextFireTime.HasValue
                ? nextFireTime.Value.ToLocalTime().ToString("yyyy-MM-dd HH:mm")
                : "—",
            CreationTime = config.CreationTime
        };
    }

    private static string FormatLogStatus(JobLogStatus status) => status switch
    {
        JobLogStatus.Running => "运行中",
        JobLogStatus.Success => "成功",
        JobLogStatus.Failed => "失败",
        JobLogStatus.Cancelled => "已取消",
        _ => status.ToString()
    };
}
