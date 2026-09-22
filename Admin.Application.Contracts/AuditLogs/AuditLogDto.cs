using System;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;

namespace Admin.AuditLogs
{
    public class AuditLogDto : EntityDto<Guid>
    {
        public Guid? UserId { get; set; }
        public string UserName { get; set; } = string.Empty;
        public string ClientIpAddress { get; set; } = string.Empty;
        public string ClientName { get; set; } = string.Empty;
        public string BrowserInfo { get; set; } = string.Empty;
        public string HttpMethod { get; set; } = string.Empty;
        public string Url { get; set; } = string.Empty;
        public int HttpStatusCode { get; set; }
        public long ExecutionDuration { get; set; }
        public DateTime ExecutionTime { get; set; }

        /// <summary>异常堆栈；无异常时为空。</summary>
        public string Exceptions { get; set; } = string.Empty;

        public string Comments { get; set; } = string.Empty;

        public string ApplicationName { get; set; } = string.Empty;

        /// <summary>该请求期间发生的方法调用，详情页按此还原调用链与入参。</summary>
        public List<AuditLogActionDto> Actions { get; set; } = new();

        /// <summary>该请求期间被审计跟踪的实体变更（含属性级原值/新值）。</summary>
        public List<EntityChangeDto> EntityChanges { get; set; } = new();
    }
}
