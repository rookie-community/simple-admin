using System;
using System.ComponentModel.DataAnnotations;

namespace Admin.Web.Models;

/// <summary>新增 / 编辑机构的提交输入。</summary>
public class OrganizationUnitSaveInput
{
    /// <summary>为空表示新增。</summary>
    public Guid? Id { get; set; }

    [Required(ErrorMessage = "请填写机构名称")]
    [StringLength(128, ErrorMessage = "机构名称长度不能超过 128 个字符")]
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>上级机构；null 表示顶级机构。</summary>
    public Guid? ParentId { get; set; }
}

/// <summary>机构成员 / 角色的增删输入。</summary>
public class OrganizationUnitMemberActionInput
{
    public Guid OrganizationUnitId { get; set; }

    /// <summary>users（成员）/ roles（角色）。</summary>
    public string Mode { get; set; } = OrganizationUnitPickerMode.Users;

    public Guid[]? Ids { get; set; }
}

/// <summary>右栏成员 / 角色表格的查询输入。</summary>
public class OrganizationUnitMemberQueryInput
{
    public Guid OrganizationUnitId { get; set; }

    public string? Mode { get; set; }

    public string? Filter { get; set; }

    public int Page { get; set; } = 1;

    public int Limit { get; set; } = 10;
}

/// <summary>新增 / 编辑定时任务的提交输入（新增与编辑共用，编辑时忽略作业类型）。</summary>
public class JobSaveInput
{
    [Required(ErrorMessage = "请填写任务名称")]
    [StringLength(64, ErrorMessage = "任务名称长度不能超过 64 个字符")]
    public string Name { get; set; } = string.Empty;

    [StringLength(64, ErrorMessage = "任务分组长度不能超过 64 个字符")]
    public string? Group { get; set; }

    /// <summary>新增时的作业类型全名。</summary>
    public string? JobTypeName { get; set; }

    [Required(ErrorMessage = "请填写 Cron 表达式")]
    [StringLength(128, ErrorMessage = "Cron 表达式长度不能超过 128 个字符")]
    public string CronExpression { get; set; } = string.Empty;

    [StringLength(256, ErrorMessage = "任务说明长度不能超过 256 个字符")]
    public string? Description { get; set; }
}
