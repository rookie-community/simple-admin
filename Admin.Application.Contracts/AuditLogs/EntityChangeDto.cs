using System;
using System.Collections.Generic;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Auditing;

namespace Admin.AuditLogs
{
    /// <summary>
    /// 审计日志详情里的一条实体变更（ABP 实体历史审计记录）。
    /// </summary>
    public class EntityChangeDto : EntityDto<Guid>
    {
        /// <summary>变更类型：Created / Updated / Deleted。</summary>
        public EntityChangeType ChangeType { get; set; }

        /// <summary>被变更实体的 Id（字符串形式）。</summary>
        public string EntityId { get; set; } = string.Empty;

        /// <summary>被变更实体的类型全名。</summary>
        public string EntityTypeFullName { get; set; } = string.Empty;

        /// <summary>变更时间。</summary>
        public DateTime ChangeTime { get; set; }

        /// <summary>属性级变更明细。</summary>
        public List<EntityPropertyChangeDto> PropertyChanges { get; set; } = new();
    }
}
