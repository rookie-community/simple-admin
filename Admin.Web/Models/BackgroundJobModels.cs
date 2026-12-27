namespace Admin.Web.Models;

/// <summary>
/// 后台作业队列页视图模型（管理线）。
/// 数据来源：社区版 BackgroundJobs 模块的 AbpBackgroundJobs 表（BackgroundJobRecord 实体）。
/// 社区版没有任何队列管理界面（Pro 能力），按架构裁决走「自研薄层 + 仓储直调」。
/// </summary>
public class BackgroundJobIndexViewModel
{
    /// <summary>是否可重试（对应 Admin.BackgroundJobs.Retry）。</summary>
    public bool CanRetry { get; set; }

    /// <summary>是否可删除（对应 Admin.BackgroundJobs.Delete）。</summary>
    public bool CanDelete { get; set; }
}

/// <summary>作业队列查询输入（layui table 数据源）。</summary>
public class BackgroundJobQueryInput
{
    public int Page { get; set; } = 1;

    public int Limit { get; set; } = 10;

    /// <summary>作业名（模糊匹配）。</summary>
    public string? JobName { get; set; }

    /// <summary>状态筛选：空 = 全部；false = 待执行；true = 已放弃。用字符串承载以便 layui 下拉直接回传。</summary>
    public string? IsAbandoned { get; set; }
}

/// <summary>作业队列列表行。</summary>
public class BackgroundJobListDto
{
    public Guid Id { get; set; }

    /// <summary>作业名（框架侧存的是作业参数类型的程序集限定名）。</summary>
    public string JobName { get; set; } = string.Empty;

    /// <summary>作业参数（JSON 串，可能很长，由前端截断到 100 字符展示、title 悬浮全文）。</summary>
    public string JobArgs { get; set; } = string.Empty;

    /// <summary>已重试次数；重试动作会清零它。</summary>
    public short TryCount { get; set; }

    public DateTime CreationTime { get; set; }

    /// <summary>下次执行时间；重试动作会把它拨到现在让 worker 立即拾取。</summary>
    public DateTime NextTryTime { get; set; }

    public DateTime? LastTryTime { get; set; }

    /// <summary>true 表示连续失败被放弃，worker 不再拾取。</summary>
    public bool IsAbandoned { get; set; }
}
