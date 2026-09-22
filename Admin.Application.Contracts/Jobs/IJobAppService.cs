using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using Volo.Abp.Application.Services;

namespace Admin.Jobs
{
    /// <summary>一个可管理的后台作业（含其触发器）的展示模型。</summary>
    public class JobDto
    {
        /// <summary>作业名称（同一分组内唯一）。</summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>作业分组。</summary>
        public string Group { get; set; } = string.Empty;

        /// <summary>作业类型全名，回传用于定位程序集里的实现。</summary>
        public string JobTypeName { get; set; } = string.Empty;

        /// <summary>作业类型的中文名。</summary>
        public string JobTypeDisplayName { get; set; } = string.Empty;

        /// <summary>作业说明。</summary>
        public string? Description { get; set; }

        public string? TriggerName { get; set; }

        public string? TriggerGroup { get; set; }

        /// <summary>Cron 表达式；非 Cron 触发器（如简单重复）返回 null。</summary>
        public string? CronExpression { get; set; }

        public DateTimeOffset? PreviousFireTime { get; set; }

        public DateTimeOffset? NextFireTime { get; set; }

        /// <summary>触发器状态：Normal / Paused / Complete / Blocked / Error / None。</summary>
        public string State { get; set; } = "None";

        /// <summary>是否禁止并发执行（同一时刻只跑一个实例）。</summary>
        public bool DisallowConcurrent { get; set; }
    }

    /// <summary>可选的作业类型（新增任务时的下拉框数据源）。</summary>
    public class JobTypeDto
    {
        public string TypeName { get; set; } = string.Empty;

        public string DisplayName { get; set; } = string.Empty;

        public string Description { get; set; } = string.Empty;

        /// <summary>新增时预填的 Cron 表达式。</summary>
        public string DefaultCron { get; set; } = string.Empty;
    }

    /// <summary>新增定时任务的输入。</summary>
    public class CreateJobInput
    {
        /// <summary>作业名称，字母数字加中划线或下划线。</summary>
        [Required]
        [StringLength(64)]
        public string Name { get; set; } = string.Empty;

        /// <summary>作业分组，留空则使用默认分组。</summary>
        [StringLength(64)]
        public string? Group { get; set; }

        /// <summary>作业类型全名，取自 <see cref="IJobAppService.GetTypesAsync"/>。</summary>
        [Required]
        public string JobTypeName { get; set; } = string.Empty;

        /// <summary>Cron 表达式（6 或 7 段）。</summary>
        [Required]
        public string CronExpression { get; set; } = string.Empty;

        [StringLength(256)]
        public string? Description { get; set; }
    }

    /// <summary>操作已有任务的输入（作业名称 + 分组构成作业标识）。</summary>
    public class JobKeyInput
    {
        [Required]
        public string Name { get; set; } = string.Empty;

        [StringLength(64)]
        public string? Group { get; set; }
    }

    /// <summary>编辑已有任务的输入：作业类型不可改，只能调整 Cron 表达式与说明。</summary>
    public class UpdateJobInput
    {
        [Required]
        public string Name { get; set; } = string.Empty;

        [StringLength(64)]
        public string? Group { get; set; }

        /// <summary>Cron 表达式（6 或 7 段）。</summary>
        [Required]
        public string CronExpression { get; set; } = string.Empty;

        [StringLength(256)]
        public string? Description { get; set; }
    }

    /// <summary>定时任务管理：读取运行中的作业与触发器，并支持新增、编辑、暂停、恢复、立即执行与删除。</summary>
    public interface IJobAppService : IApplicationService
    {
        Task<List<JobDto>> GetListAsync();

        Task<List<JobTypeDto>> GetTypesAsync();

        Task<JobDto> CreateAsync(CreateJobInput input);

        Task<JobDto> UpdateAsync(UpdateJobInput input);

        Task PauseAsync(JobKeyInput input);

        Task ResumeAsync(JobKeyInput input);

        /// <summary>立即执行一次（不影响既有调度）。</summary>
        Task TriggerNowAsync(JobKeyInput input);

        Task DeleteAsync(JobKeyInput input);
    }
}
