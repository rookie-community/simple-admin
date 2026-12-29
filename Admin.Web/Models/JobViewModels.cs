namespace Admin.Web.Models;

/// <summary>执行日志弹窗（iframe 页）视图模型。</summary>
public class JobLogsViewModel
{
    /// <summary>当前任务配置（提供 Id 与显示名称）。</summary>
    public Admin.Jobs.JobConfigFormDto Config { get; set; } = new();

    /// <summary>是否显示「清空日志」按钮。</summary>
    public bool CanClearLogs { get; set; }
}
