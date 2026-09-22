using System;
using Volo.Abp.Application.Dtos;

namespace Admin.AuditLogs
{
    /// <summary>
    /// 实体变更里的单个属性变更（原值 → 新值）。
    /// </summary>
    public class EntityPropertyChangeDto : EntityDto<Guid>
    {
        /// <summary>属性类型全名。</summary>
        public string PropertyTypeFullName { get; set; } = string.Empty;

        /// <summary>属性名。</summary>
        public string PropertyName { get; set; } = string.Empty;

        /// <summary>原值（可能为空；超长值由 ABP 按列限制截断存储）。</summary>
        public string OriginalValue { get; set; } = string.Empty;

        /// <summary>新值（可能为空；超长值由 ABP 按列限制截断存储）。</summary>
        public string NewValue { get; set; } = string.Empty;
    }
}
