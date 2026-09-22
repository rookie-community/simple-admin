using Microsoft.AspNetCore.Authorization;
using Quartz;
using Quartz.Impl.Matchers;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Services;

namespace Admin.Jobs
{
    /// <summary>
    /// 定时任务管理。直接读写 Quartz 的 <see cref="IScheduler"/>：
    /// 作业本身存放在调度器里（当前是内存存储），登记在 <see cref="JobRegistry"/> 的类型才允许被创建。
    /// </summary>
    [Authorize]
    public class JobAppService : ApplicationService, IJobAppService
    {
        private readonly ISchedulerFactory _schedulerFactory;

        public JobAppService(ISchedulerFactory schedulerFactory)
        {
            _schedulerFactory = schedulerFactory;
        }

        public async Task<List<JobDto>> GetListAsync()
        {
            var scheduler = await _schedulerFactory.GetScheduler();
            var jobKeys = await scheduler.GetJobKeys(GroupMatcher<JobKey>.AnyGroup());
            var result = new List<JobDto>();

            foreach (var jobKey in jobKeys.OrderBy(x => x.Group).ThenBy(x => x.Name))
            {
                var jobDetail = await scheduler.GetJobDetail(jobKey);

                if (jobDetail is null)
                {
                    continue;
                }

                var triggers = await scheduler.GetTriggersOfJob(jobKey);

                if (triggers.Count == 0)
                {
                    // 只登记了作业、还没挂触发器的情况也要展示出来
                    result.Add(MapToDto(jobDetail, null, TriggerState.None));
                    continue;
                }

                foreach (var trigger in triggers)
                {
                    var state = await scheduler.GetTriggerState(trigger.Key);
                    result.Add(MapToDto(jobDetail, trigger, state));
                }
            }

            return result;
        }

        public Task<List<JobTypeDto>> GetTypesAsync()
        {
            return Task.FromResult(JobRegistry.All
                .Select(x => new JobTypeDto
                {
                    TypeName = x.TypeName,
                    DisplayName = x.DisplayName,
                    Description = x.Description,
                    DefaultCron = x.DefaultCron
                })
                .ToList());
        }

        public async Task<JobDto> CreateAsync(CreateJobInput input)
        {
            var descriptor = JobRegistry.Find(input.JobTypeName)
                ?? throw new UserFriendlyException("作业类型不存在或未登记到作业注册表");

            if (!CronExpression.IsValidExpression(input.CronExpression))
            {
                throw new UserFriendlyException("Cron 表达式无效，请检查格式（如 0 0/5 * * * ?）");
            }

            var group = ResolveGroup(input.Group);
            var name = input.Name.Trim();
            var jobKey = new JobKey(name, group);
            var scheduler = await _schedulerFactory.GetScheduler();

            if (await scheduler.CheckExists(jobKey))
            {
                throw new UserFriendlyException($"分组 {group} 下已存在名为 {name} 的任务");
            }

            var jobDetail = JobBuilder.Create(descriptor.Type)
                .WithIdentity(jobKey)
                .WithDescription(input.Description ?? descriptor.Description)
                .StoreDurably()
                .Build();

            await scheduler.AddJob(jobDetail, replace: false);

            var trigger = TriggerBuilder.Create()
                .WithIdentity(name + "-trigger", group)
                .ForJob(jobKey)
                .WithDescription(descriptor.DisplayName)
                .WithCronSchedule(input.CronExpression)
                .Build();

            await scheduler.ScheduleJob(trigger);

            return MapToDto(jobDetail, trigger, await scheduler.GetTriggerState(trigger.Key));
        }

        public async Task<JobDto> UpdateAsync(UpdateJobInput input)
        {
            if (!CronExpression.IsValidExpression(input.CronExpression))
            {
                throw new UserFriendlyException("Cron 表达式无效，请检查格式（如 0 0/5 * * * ?）");
            }

            var scheduler = await _schedulerFactory.GetScheduler();
            var jobKey = await EnsureJobExistsAsync(scheduler, new JobKeyInput { Name = input.Name, Group = input.Group });
            var existing = await scheduler.GetJobDetail(jobKey)
                ?? throw new UserFriendlyException("任务不存在，可能已被其它会话删除，请刷新列表");

            // 作业类型不允许改：换了类型等于换了一个任务，应当删除后新建
            var jobDetail = JobBuilder.Create(existing.JobType)
                .WithIdentity(jobKey)
                .WithDescription(input.Description ?? existing.Description)
                .StoreDurably()
                .Build();

            await scheduler.AddJob(jobDetail, replace: true);

            var triggerKey = (await scheduler.GetTriggersOfJob(jobKey)).FirstOrDefault()?.Key;

            var trigger = triggerKey is null
                ? TriggerBuilder.Create()
                    .WithIdentity(input.Name + "-trigger", jobKey.Group)
                    .ForJob(jobKey)
                    .WithDescription(JobRegistry.GetDisplayName(existing.JobType))
                    .WithCronSchedule(input.CronExpression)
                    .Build()
                : TriggerBuilder.Create()
                    .WithIdentity(triggerKey)
                    .ForJob(jobKey)
                    .WithDescription(JobRegistry.GetDisplayName(existing.JobType))
                    .WithCronSchedule(input.CronExpression)
                    .Build();

            if (triggerKey is null)
            {
                await scheduler.ScheduleJob(trigger);
            }
            else
            {
                await scheduler.RescheduleJob(triggerKey, trigger);
            }

            return MapToDto(jobDetail, trigger, await scheduler.GetTriggerState(trigger.Key));
        }

        public async Task PauseAsync(JobKeyInput input)
        {
            var scheduler = await _schedulerFactory.GetScheduler();
            var jobKey = await EnsureJobExistsAsync(scheduler, input);
            var triggerKey = await GetFirstTriggerKeyAsync(scheduler, jobKey);

            if (triggerKey is not null)
            {
                var state = await scheduler.GetTriggerState(triggerKey);

                if (state == TriggerState.Paused)
                {
                    throw new UserFriendlyException("该任务已处于暂停状态");
                }

                await scheduler.PauseTrigger(triggerKey);
                return;
            }

            await scheduler.PauseJob(jobKey);
        }

        public async Task ResumeAsync(JobKeyInput input)
        {
            var scheduler = await _schedulerFactory.GetScheduler();
            var jobKey = await EnsureJobExistsAsync(scheduler, input);
            var triggerKey = await GetFirstTriggerKeyAsync(scheduler, jobKey);

            if (triggerKey is not null)
            {
                var state = await scheduler.GetTriggerState(triggerKey);

                if (state is TriggerState.Normal or TriggerState.Blocked)
                {
                    throw new UserFriendlyException("该任务正在运行中，无需恢复");
                }

                // 已结束（Complete）的触发器无法恢复，只能重新调度一个
                if (state == TriggerState.Complete)
                {
                    throw new UserFriendlyException("该触发器已执行完毕，请删除后重新创建任务");
                }

                await scheduler.ResumeTrigger(triggerKey);
                return;
            }

            await scheduler.ResumeJob(jobKey);
        }

        public async Task TriggerNowAsync(JobKeyInput input)
        {
            var scheduler = await _schedulerFactory.GetScheduler();
            var jobKey = await EnsureJobExistsAsync(scheduler, input);

            await scheduler.TriggerJob(jobKey);
        }

        public async Task DeleteAsync(JobKeyInput input)
        {
            var scheduler = await _schedulerFactory.GetScheduler();
            var jobKey = await EnsureJobExistsAsync(scheduler, input);

            // 删除作业会连带删除它名下的所有触发器
            if (!await scheduler.DeleteJob(jobKey))
            {
                throw new UserFriendlyException("任务删除失败，请刷新后重试");
            }
        }

        private static async Task<JobKey> EnsureJobExistsAsync(IScheduler scheduler, JobKeyInput input)
        {
            var jobKey = new JobKey(input.Name, ResolveGroup(input.Group));

            if (!await scheduler.CheckExists(jobKey))
            {
                throw new UserFriendlyException("任务不存在，可能已被其它会话删除，请刷新列表");
            }

            return jobKey;
        }

        private static async Task<TriggerKey?> GetFirstTriggerKeyAsync(IScheduler scheduler, JobKey jobKey)
        {
            var triggers = await scheduler.GetTriggersOfJob(jobKey);
            return triggers.FirstOrDefault()?.Key;
        }

        private static string ResolveGroup(string? group) =>
            string.IsNullOrWhiteSpace(group) ? ScheduledJobSeeder.DefaultGroup : group!.Trim();

        private static JobDto MapToDto(IJobDetail jobDetail, ITrigger? trigger, TriggerState state) => new()
        {
            Name = jobDetail.Key.Name,
            Group = jobDetail.Key.Group,
            JobTypeName = jobDetail.JobType.FullName ?? jobDetail.JobType.Name,
            JobTypeDisplayName = JobRegistry.GetDisplayName(jobDetail.JobType),
            Description = jobDetail.Description,
            DisallowConcurrent = jobDetail.JobType.IsDefined(typeof(DisallowConcurrentExecutionAttribute), inherit: true),
            TriggerName = trigger?.Key.Name,
            TriggerGroup = trigger?.Key.Group,
            CronExpression = (trigger as ICronTrigger)?.CronExpressionString,
            PreviousFireTime = trigger?.GetPreviousFireTimeUtc(),
            NextFireTime = trigger?.GetNextFireTimeUtc(),
            State = state.ToString()
        };
    }
}
