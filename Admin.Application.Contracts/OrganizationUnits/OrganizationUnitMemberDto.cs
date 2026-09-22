using System;
using Volo.Abp.Application.Dtos;

namespace Admin.OrganizationUnits
{
    /// <summary>
    /// 组织单元成员（用户）。只保留列表与选择器需要的字段，
    /// 不直接复用 IdentityUserDto，避免把 ABP DTO 的字段集暴露给视图。
    /// </summary>
    public class OrganizationUnitMemberDto
    {
        public Guid Id { get; set; }

        public string UserName { get; set; } = string.Empty;

        public string? Name { get; set; }

        public string? Surname { get; set; }

        public string? Email { get; set; }

        public string? PhoneNumber { get; set; }

        public bool IsActive { get; set; }
    }

    /// <summary>组织单元角色。</summary>
    public class OrganizationUnitRoleItemDto
    {
        public Guid Id { get; set; }

        public string Name { get; set; } = string.Empty;

        public bool IsStatic { get; set; }

        public bool IsDefault { get; set; }
    }

    /// <summary>组织单元成员 / 角色的查询输入。</summary>
    public class GetOrganizationUnitMembersInput : PagedAndSortedResultRequestDto
    {
        /// <summary>组织单元Id。</summary>
        public Guid OrganizationUnitId { get; set; }

        /// <summary>按用户名 / 姓名过滤。</summary>
        public string? Filter { get; set; }
    }

    /// <summary>批量添加 / 移除成员或角色的输入。</summary>
    public class UpdateOrganizationUnitMembersInput
    {
        public Guid OrganizationUnitId { get; set; }

        public Guid[] Ids { get; set; } = Array.Empty<Guid>();
    }
}
