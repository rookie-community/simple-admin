namespace Admin.Web.Models;

/// <summary>
/// 定时任务列表页视图模型：携带当前登录用户的按钮级权限，用于控制工具栏与行操作按钮显隐。
/// </summary>
public class JobIndexViewModel
{
    public bool CanCreate { get; set; }

    public bool CanUpdate { get; set; }

    public bool CanDelete { get; set; }

    public bool CanToggle { get; set; }

    public bool CanRunOnce { get; set; }

    public bool CanViewLogs { get; set; }
}

/// <summary>执行日志弹窗（iframe 页）视图模型。</summary>
public class JobLogsViewModel
{
    /// <summary>当前任务配置（提供 Id 与显示名称）。</summary>
    public Admin.Jobs.JobConfigFormDto Config { get; set; } = new();

    /// <summary>是否显示「清空日志」按钮。</summary>
    public bool CanClearLogs { get; set; }
}
