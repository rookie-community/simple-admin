using System;
using Volo.Abp.Application.Dtos;

namespace Admin.AuditLogs
{
    /// <summary>
    /// 审计日志详情里的一次方法调用（ABP 记录的业务动作）。
    /// </summary>
    public class AuditLogActionDto : EntityDto<Guid>
    {
        /// <summary>所属服务 / 类名。</summary>
        public string ServiceName { get; set; } = string.Empty;

        /// <summary>方法名。</summary>
        public string MethodName { get; set; } = string.Empty;

        /// <summary>入参（JSON 文本，可能被 PII 脱敏）。</summary>
        public string Parameters { get; set; } = string.Empty;

        public DateTime ExecutionTime { get; set; }

        public int ExecutionDuration { get; set; }
    }
}
