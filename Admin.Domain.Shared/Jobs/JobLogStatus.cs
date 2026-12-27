namespace Admin.Jobs;

/// <summary>
/// 任务执行状态：与一次触发的生命周期对应（开始写入 Running，结束更新为终态）。
/// </summary>
public enum JobLogStatus
{
    Running = 0,

    Success = 1,

    Failed = 2,

    Cancelled = 3
}
