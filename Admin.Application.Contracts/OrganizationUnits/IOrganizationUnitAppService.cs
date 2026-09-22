using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Admin.OrganizationUnits
{
    /// <summary>
    /// 组织单元应用服务接口
    /// </summary>
    public interface IOrganizationUnitAppService : IApplicationService
    {
        /// <summary>
        /// 获取组织单元列表（树形结构）
        /// </summary>
        Task<PagedResultDto<OrganizationUnitDto>> GetListAsync(GetOrganizationUnitsInput input);

        /// <summary>
        /// 获取单个组织单元详情
        /// </summary>
        Task<OrganizationUnitDto> GetAsync(Guid id);

        /// <summary>
        /// 创建组织单元
        /// </summary>
        Task<OrganizationUnitDto> CreateAsync(CreateOrganizationUnitInput input);

        /// <summary>
        /// 更新组织单元（改名 / 调整上级）
        /// </summary>
        Task<OrganizationUnitDto> UpdateAsync(UpdateOrganizationUnitInput input);

        /// <summary>
        /// 删除组织单元
        /// </summary>
        Task DeleteAsync(Guid id);

        /// <summary>
        /// 获取组织单元已有的成员（用户）
        /// </summary>
        Task<PagedResultDto<OrganizationUnitMemberDto>> GetUsersAsync(GetOrganizationUnitMembersInput input);

        /// <summary>
        /// 获取尚未加入该组织单元的成员（用于「添加成员」选择器）
        /// </summary>
        Task<PagedResultDto<OrganizationUnitMemberDto>> GetUnaddedUsersAsync(GetOrganizationUnitMembersInput input);

        /// <summary>
        /// 批量添加成员到组织单元
        /// </summary>
        Task AddUsersAsync(UpdateOrganizationUnitMembersInput input);

        /// <summary>
        /// 批量从组织单元移除成员
        /// </summary>
        Task RemoveUsersAsync(UpdateOrganizationUnitMembersInput input);

        /// <summary>
        /// 获取组织单元已有的角色
        /// </summary>
        Task<PagedResultDto<OrganizationUnitRoleItemDto>> GetRolesAsync(GetOrganizationUnitMembersInput input);

        /// <summary>
        /// 获取尚未加入该组织单元的角色（用于「添加角色」选择器）
        /// </summary>
        Task<PagedResultDto<OrganizationUnitRoleItemDto>> GetUnaddedRolesAsync(GetOrganizationUnitMembersInput input);

        /// <summary>
        /// 批量添加角色到组织单元
        /// </summary>
        Task AddRolesAsync(UpdateOrganizationUnitMembersInput input);

        /// <summary>
        /// 批量从组织单元移除角色
        /// </summary>
        Task RemoveRolesAsync(UpdateOrganizationUnitMembersInput input);
    }
}
