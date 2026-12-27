using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Admin.Jobs;

/// <summary>任务配置列表项（含调度器计算的下次执行时间）。</summary>
public class JobConfigDto : EntityDto<Guid>
{
    /// <summary>Quartz JobKey 名称（全局唯一，创建后不可修改）。</summary>
    public string JobName { get; set; } = string.Empty;

    /// <summary>界面展示名称。</summary>
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>任务分组（Quartz JobKey / TriggerKey 分组）。</summary>
    public string JobGroup { get; set; } = string.Empty;

    /// <summary>作业实现类完整类型名。</summary>
    public string JobType { get; set; } = string.Empty;

    /// <summary>作业类型显示名称（由服务层按类型补齐）。</summary>
    public string JobTypeDisplayName { get; set; } = string.Empty;

    public string CronExpression { get; set; } = string.Empty;

    public string? Description { get; set; }

    public bool IsEnabled { get; set; }

    /// <summary>调度器给出的下次触发时间，停用或未注册时为 null。</summary>
    public DateTimeOffset? NextFireTime { get; set; }

    public DateTime CreationTime { get; set; }

    /// <summary>下次执行时间的展示文本（服务端格式化，供客户端直接绑定）。</summary>
    public string NextFireTimeText { get; set; } = "—";
}

/// <summary>新增 / 编辑任务表单模型。</summary>
public class JobConfigFormDto : EntityDto<Guid>
{
    public string JobName { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string JobGroup { get; set; } = string.Empty;

    public string JobType { get; set; } = string.Empty;

    public string CronExpression { get; set; } = string.Empty;

    public string? Description { get; set; }

    public bool IsEnabled { get; set; } = true;

    /// <summary>创建 / 编辑表单共用的作业类型下拉项。</summary>
    public IReadOnlyList<JobTypeDto> JobTypes { get; set; } = Array.Empty<JobTypeDto>();

    /// <summary>主键为空表示新增。</summary>
    public bool IsEdit => Id != Guid.Empty;
}

/// <summary>任务执行日志项。</summary>
public class JobLogDto : EntityDto<Guid>
{
    public Guid JobConfigId { get; set; }

    /// <summary>来自关联的 JobConfig，由服务层补齐。</summary>
    public string JobName { get; set; } = string.Empty;

    public string JobGroup { get; set; } = string.Empty;

    public JobLogStatus Status { get; set; }

    public DateTime StartTime { get; set; }

    public DateTime? EndTime { get; set; }

    public long DurationMs { get; set; }

    public string? ErrorMessage { get; set; }

    public DateTime CreationTime { get; set; }

    /// <summary>执行状态的展示文本（服务端格式化，供客户端直接绑定）。</summary>
    public string StatusText { get; set; } = string.Empty;

    /// <summary>耗时的展示文本（运行中为“—”，服务端格式化）。</summary>
    public string DurationText { get; set; } = string.Empty;

    /// <summary>开始时间的展示文本（服务端格式化）。</summary>
    public string StartTimeText { get; set; } = string.Empty;

    /// <summary>结束时间的展示文本（未结束时为“—”，服务端格式化）。</summary>
    public string EndTimeText { get; set; } = string.Empty;
}

/// <summary>下拉可选的作业类型。</summary>
public class JobTypeDto
{
    /// <summary>完整类型名，提交后保存到 JobConfig.JobType。</summary>
    public string Value { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    /// <summary>新增时预填的 Cron 表达式。</summary>
    public string DefaultCron { get; set; } = string.Empty;
}

/// <summary>任务配置分页查询输入。</summary>
public class GetJobConfigsInput : PagedResultRequestDto
{
    /// <summary>匹配任务名称 / 显示名称 / 作业类型。</summary>
    public string? Filter { get; set; }
}

/// <summary>任务执行日志分页查询输入。</summary>
public class GetJobLogsInput : PagedResultRequestDto
{
    /// <summary>为空表示查询全部任务的日志。</summary>
    public Guid? JobConfigId { get; set; }

    public JobLogStatus? Status { get; set; }
}

/// <summary>新增任务配置的输入。</summary>
public class CreateJobConfigInput
{
    [Required(ErrorMessage = "请填写任务名称")]
    [StringLength(64, ErrorMessage = "任务名称长度不能超过 64 个字符")]
    [RegularExpression("^[A-Za-z0-9_.-]+$", ErrorMessage = "任务名称只能包含字母、数字、下划线、中划线和点")]
    public string JobName { get; set; } = string.Empty;

    [Required(ErrorMessage = "请填写显示名称")]
    [StringLength(64, ErrorMessage = "显示名称长度不能超过 64 个字符")]
    public string DisplayName { get; set; } = string.Empty;

    [Required(ErrorMessage = "请填写任务分组")]
    [StringLength(64, ErrorMessage = "任务分组长度不能超过 64 个字符")]
    [RegularExpression("^[A-Za-z0-9_.-]+$", ErrorMessage = "任务分组只能包含字母、数字、下划线、中划线和点")]
    public string JobGroup { get; set; } = "Default";

    [Required(ErrorMessage = "请选择作业类型")]
    [StringLength(256, ErrorMessage = "作业类型长度不能超过 256 个字符")]
    public string JobType { get; set; } = string.Empty;

    [Required(ErrorMessage = "请填写 Cron 表达式")]
    [StringLength(128, ErrorMessage = "Cron 表达式长度不能超过 128 个字符")]
    public string CronExpression { get; set; } = string.Empty;

    [StringLength(256, ErrorMessage = "说明长度不能超过 256 个字符")]
    public string? Description { get; set; }

    public bool IsEnabled { get; set; } = true;
}

/// <summary>编辑任务配置的输入（任务名称 / 分组是调度器 Key，创建后不可修改）。</summary>
public class UpdateJobConfigInput
{
    [Required]
    public Guid Id { get; set; }

    [Required(ErrorMessage = "请填写显示名称")]
    [StringLength(64, ErrorMessage = "显示名称长度不能超过 64 个字符")]
    public string DisplayName { get; set; } = string.Empty;

    [Required(ErrorMessage = "请选择作业类型")]
    [StringLength(256, ErrorMessage = "作业类型长度不能超过 256 个字符")]
    public string JobType { get; set; } = string.Empty;

    [Required(ErrorMessage = "请填写 Cron 表达式")]
    [StringLength(128, ErrorMessage = "Cron 表达式长度不能超过 128 个字符")]
    public string CronExpression { get; set; } = string.Empty;

    [StringLength(256, ErrorMessage = "说明长度不能超过 256 个字符")]
    public string? Description { get; set; }

    public bool IsEnabled { get; set; } = true;
}

/// <summary>批量操作（删除）任务配置的输入。</summary>
public class DeleteJobConfigsInput
{
    public List<Guid> Ids { get; set; } = new();
}

/// <summary>批量启停任务配置的输入。</summary>
public class SetJobConfigEnabledInput
{
    public List<Guid> Ids { get; set; } = new();

    public bool IsEnabled { get; set; }
}

/// <summary>
/// 定时任务管理（配置表 AppJobConfigs + 日志表 AppJobLogs 持久化）：
/// 配置读写以配置表为准并同步 Quartz 调度器；日志支持分页查询与清空。
/// </summary>
public interface IJobAppService : IApplicationService
{
    /// <summary>分页查询任务配置（含调度器计算的下次执行时间）。</summary>
    Task<PagedResultDto<JobConfigDto>> GetListAsync(GetJobConfigsInput input);

    /// <summary>新增任务表单初始数据。</summary>
    Task<JobConfigFormDto> GetCreateFormAsync();

    /// <summary>编辑任务表单数据；任务不存在时返回 null。</summary>
    Task<JobConfigFormDto?> GetEditFormAsync(Guid id);

    /// <summary>新增任务：校验通过后落库并同步调度器。</summary>
    Task<JobConfigDto> CreateAsync(CreateJobConfigInput input);

    /// <summary>编辑任务：更新显示名称 / 作业类型 / Cron / 说明 / 状态并同步调度器。</summary>
    Task<JobConfigDto> UpdateAsync(UpdateJobConfigInput input);

    /// <summary>批量删除任务：同步删除执行日志并从调度器移除；返回实际删除的条数。</summary>
    Task<int> DeleteAsync(DeleteJobConfigsInput input);

    /// <summary>批量启动 / 暂停：更新启用状态并同步调度器；返回状态发生变化的条数。</summary>
    Task<int> SetEnabledAsync(SetJobConfigEnabledInput input);

    /// <summary>立即执行一次（不影响原有 Cron 计划）。</summary>
    Task RunOnceAsync(Guid id);

    /// <summary>分页查询执行日志。</summary>
    Task<PagedResultDto<JobLogDto>> GetLogListAsync(GetJobLogsInput input);

    /// <summary>清空执行日志；jobConfigId 为空表示清空全部日志；返回实际删除的条数。</summary>
    Task<int> ClearLogsAsync(Guid? jobConfigId);
}
