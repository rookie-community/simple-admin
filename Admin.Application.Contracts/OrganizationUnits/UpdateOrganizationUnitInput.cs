using System;
using System.ComponentModel.DataAnnotations;

namespace Admin.OrganizationUnits
{
    /// <summary>
    /// 更新组织单元输入
    /// </summary>
    public class UpdateOrganizationUnitInput
    {
        /// <summary>
        /// 机构ID
        /// </summary>
        public Guid Id { get; set; }

        /// <summary>
        /// 机构名称
        /// </summary>
        [Required]
        [StringLength(128)]
        public string DisplayName { get; set; } = string.Empty;

        /// <summary>
        /// 上级机构Id；null 表示移动到顶级。与原值一致时不触发移动。
        /// </summary>
        public Guid? ParentId { get; set; }

        /// <summary>
        /// 排序号
        /// </summary>
        public int SortOrder { get; set; }
    }
}
