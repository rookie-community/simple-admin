using System;
using System.Collections.Generic;

namespace Admin.Web.Models;

/// <summary>定时任务列表页视图模型。</summary>
public class JobIndexViewModel
{
    /// <summary>可选作业类型，用于「新增任务」的作业类型下拉框。</summary>
    public List<JobTypeOptionDto> JobTypes { get; set; } = new();

    /// <summary>默认作业分组。</summary>
    public string DefaultGroup { get; set; } = "Admin";
}

/// <summary>作业类型选项。</summary>
public class JobTypeOptionDto
{
    public string TypeName { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;

    public string DefaultCron { get; set; } = string.Empty;
}

/// <summary>新增 / 编辑定时任务的表单模型（iframe 表单页专用）。</summary>
public class JobFormDto
{
    /// <summary>为空表示新增。</summary>
    public string? Name { get; set; }

    public string? Group { get; set; }

    public string? JobTypeName { get; set; }

    public string? CronExpression { get; set; }

    public string? Description { get; set; }

    public bool IsEdit => !string.IsNullOrWhiteSpace(Name);

    /// <summary>可选作业类型（新增时才有意义）。</summary>
    public List<JobTypeOptionDto> JobTypes { get; set; } = new();
}

/// <summary>任务行的操作标识：作业名 + 分组。</summary>
public class JobActionInput
{
    public string Name { get; set; } = string.Empty;

    public string? Group { get; set; }
}

/// <summary>任务详情（只读弹层）。</summary>
public class JobDetailDto
{
    public string Name { get; set; } = string.Empty;

    public string Group { get; set; } = string.Empty;

    public string JobTypeName { get; set; } = string.Empty;

    public string JobTypeDisplayName { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string? TriggerName { get; set; }

    public string? CronExpression { get; set; }

    public DateTimeOffset? PreviousFireTime { get; set; }

    public DateTimeOffset? NextFireTime { get; set; }

    public string State { get; set; } = string.Empty;

    public bool DisallowConcurrent { get; set; }
}
