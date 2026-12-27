using Admin.Permissions;
using Microsoft.AspNetCore.Authorization;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.Identity;

namespace Admin.OrganizationUnits
{
    /// <summary>
    /// 组织单元应用服务实现。
    /// 维护动作全部走 ABP 的 <see cref="OrganizationUnitManager"/> 与 <see cref="IdentityUserManager"/>，
    /// 层级编码（Code）、父级校验、成员上限等约束都由它们保证，不在应用层手工拼接。
    /// </summary>
    [Authorize(AdminPermissions.OrganizationUnits)]
    public class OrganizationUnitAppService : ApplicationService, IOrganizationUnitAppService
    {
        private readonly IOrganizationUnitRepository _organizationUnitRepository;
        private readonly OrganizationUnitManager _organizationUnitManager;
        private readonly IdentityUserManager _identityUserManager;

        public OrganizationUnitAppService(
            IOrganizationUnitRepository organizationUnitRepository,
            OrganizationUnitManager organizationUnitManager,
            IdentityUserManager identityUserManager)
        {
            _organizationUnitRepository = organizationUnitRepository;
            _organizationUnitManager = organizationUnitManager;
            _identityUserManager = identityUserManager;
        }

        /// <summary>
        /// 获取组织单元列表（树形结构）
        /// </summary>
        public async Task<PagedResultDto<OrganizationUnitDto>> GetListAsync(GetOrganizationUnitsInput input)
        {
            var sorting = input.Sorting.IsNullOrWhiteSpace() ? nameof(OrganizationUnit.Code) : input.Sorting;
            var organizationUnits = await _organizationUnitRepository.GetListAsync(sorting);

            var all = organizationUnits.Select(MapToDto).ToList();
            var keyword = input.Filter?.Trim();

            // 关键字过滤命中某个节点时，其祖先也要保留，否则树会断链
            if (!keyword.IsNullOrWhiteSpace())
            {
                var matched = all
                    .Where(x => x.DisplayName.Contains(keyword!, StringComparison.OrdinalIgnoreCase)
                                || x.Code.Contains(keyword!, StringComparison.OrdinalIgnoreCase))
                    .Select(x => x.Id)
                    .ToHashSet();

                var keep = new HashSet<Guid>(matched);
                foreach (var id in matched)
                {
                    var current = all.FirstOrDefault(x => x.Id == id);
                    while (current?.ParentId is not null)
                    {
                        keep.Add(current.ParentId.Value);
                        var parentId = current.ParentId.Value;
                        current = all.FirstOrDefault(x => x.Id == parentId);
                    }
                }

                all = all.Where(x => keep.Contains(x.Id)).ToList();
            }

            return new PagedResultDto<OrganizationUnitDto>
            {
                TotalCount = all.Count,
                Items = BuildTree(all, input.ParentId)
            };
        }

        /// <summary>
        /// 获取单个组织单元详情
        /// </summary>
        public async Task<OrganizationUnitDto> GetAsync(Guid id)
        {
            var organizationUnit = await _organizationUnitRepository.GetAsync(id);
            return MapToDto(organizationUnit);
        }

        /// <summary>
        /// 创建组织单元
        /// </summary>
        [Authorize(AdminPermissions.OrganizationUnitActions.Create)]
        public async Task<OrganizationUnitDto> CreateAsync(CreateOrganizationUnitInput input)
        {
            var displayName = input.DisplayName.Trim();

            // 上级机构不存在时 Manager 会抛业务异常
            await EnsureNameNotDuplicatedAsync(displayName, input.ParentId);

            var organizationUnit = new OrganizationUnit(
                GuidGenerator.Create(),
                displayName,
                input.ParentId,
                CurrentTenant.Id);

            // 由 Manager 负责生成层级编码（Code）
            await _organizationUnitManager.CreateAsync(organizationUnit);

            return MapToDto(organizationUnit);
        }

        /// <summary>
        /// 更新组织单元（改名 / 调整上级）
        /// </summary>
        [Authorize(AdminPermissions.OrganizationUnitActions.Update)]
        public async Task<OrganizationUnitDto> UpdateAsync(UpdateOrganizationUnitInput input)
        {
            var organizationUnit = await _organizationUnitRepository.GetAsync(input.Id);
            var displayName = input.DisplayName.Trim();

            if (!string.Equals(organizationUnit.DisplayName, displayName, StringComparison.Ordinal))
            {
                await EnsureNameNotDuplicatedAsync(displayName, organizationUnit.ParentId, input.Id);

                // DisplayName 是实体上唯一公开可写、且由 Manager 校验的字段
                organizationUnit.DisplayName = displayName;
                await _organizationUnitManager.UpdateAsync(organizationUnit);
            }

            // 调整上级：换成自己的子孙节点会被 Manager 拒绝
            if (input.ParentId != organizationUnit.ParentId)
            {
                await _organizationUnitManager.MoveAsync(input.Id, input.ParentId);
                organizationUnit = await _organizationUnitRepository.GetAsync(input.Id);
            }

            return MapToDto(organizationUnit);
        }

        /// <summary>
        /// 删除组织单元
        /// </summary>
        [Authorize(AdminPermissions.OrganizationUnitActions.Delete)]
        public async Task DeleteAsync(Guid id)
        {
            await _organizationUnitManager.DeleteAsync(id);
        }

        /// <summary>
        /// 获取组织单元已有的成员（用户）
        /// </summary>
        public async Task<PagedResultDto<OrganizationUnitMemberDto>> GetUsersAsync(GetOrganizationUnitMembersInput input)
        {
            var organizationUnit = await _organizationUnitRepository.GetAsync(input.OrganizationUnitId);
            var filter = NormalizeFilter(input.Filter);

            var totalCount = await _organizationUnitRepository.GetMembersCountAsync(organizationUnit, filter);
            var users = await _organizationUnitRepository.GetMembersAsync(
                organizationUnit,
                nameof(IdentityUser.UserName),
                input.MaxResultCount,
                input.SkipCount,
                filter);

            return new PagedResultDto<OrganizationUnitMemberDto>(totalCount, users.Select(MapToMemberDto).ToList());
        }

        /// <summary>
        /// 获取尚未加入该组织单元的成员（用于「添加成员」选择器）
        /// </summary>
        public async Task<PagedResultDto<OrganizationUnitMemberDto>> GetUnaddedUsersAsync(GetOrganizationUnitMembersInput input)
        {
            var organizationUnit = await _organizationUnitRepository.GetAsync(input.OrganizationUnitId);
            var filter = NormalizeFilter(input.Filter);

            var totalCount = await _organizationUnitRepository.GetUnaddedUsersCountAsync(organizationUnit, filter);
            var users = await _organizationUnitRepository.GetUnaddedUsersAsync(
                organizationUnit,
                nameof(IdentityUser.UserName),
                input.MaxResultCount,
                input.SkipCount,
                filter);

            return new PagedResultDto<OrganizationUnitMemberDto>(totalCount, users.Select(MapToMemberDto).ToList());
        }

        /// <summary>
        /// 批量添加成员到组织单元
        /// </summary>
        [Authorize(AdminPermissions.OrganizationUnitActions.ManageMembers)]
        public async Task AddUsersAsync(UpdateOrganizationUnitMembersInput input)
        {
            await EnsureIdsNotEmptyAsync(input.Ids, "请先选择要添加的成员");

            foreach (var userId in input.Ids.Distinct())
            {
                await _identityUserManager.AddToOrganizationUnitAsync(userId, input.OrganizationUnitId);
            }

            await SaveChangesAsync();
        }

        /// <summary>
        /// 批量从组织单元移除成员
        /// </summary>
        [Authorize(AdminPermissions.OrganizationUnitActions.ManageMembers)]
        public async Task RemoveUsersAsync(UpdateOrganizationUnitMembersInput input)
        {
            await EnsureIdsNotEmptyAsync(input.Ids, "请先选择要移除的成员");

            foreach (var userId in input.Ids.Distinct())
            {
                await _identityUserManager.RemoveFromOrganizationUnitAsync(userId, input.OrganizationUnitId);
            }

            await SaveChangesAsync();
        }

        /// <summary>
        /// 获取组织单元已有的角色
        /// </summary>
        public async Task<PagedResultDto<OrganizationUnitRoleItemDto>> GetRolesAsync(GetOrganizationUnitMembersInput input)
        {
            var organizationUnit = await _organizationUnitRepository.GetAsync(input.OrganizationUnitId);
            var roles = await _organizationUnitRepository.GetRolesAsync(organizationUnit, nameof(IdentityRole.Name));

            return PageRoles(roles, input);
        }

        /// <summary>
        /// 获取尚未加入该组织单元的角色（用于「添加角色」选择器）
        /// </summary>
        public async Task<PagedResultDto<OrganizationUnitRoleItemDto>> GetUnaddedRolesAsync(GetOrganizationUnitMembersInput input)
        {
            var organizationUnit = await _organizationUnitRepository.GetAsync(input.OrganizationUnitId);
            var filter = NormalizeFilter(input.Filter);

            var totalCount = await _organizationUnitRepository.GetUnaddedRolesCountAsync(organizationUnit, filter);
            var roles = await _organizationUnitRepository.GetUnaddedRolesAsync(
                organizationUnit,
                nameof(IdentityRole.Name),
                input.MaxResultCount,
                input.SkipCount,
                filter);

            // 内置角色（admin 等）只在首次创建时加入，不允许再手工挂到机构上
            var items = roles.Where(x => !x.IsStatic).Select(MapToRoleDto).ToList();

            return new PagedResultDto<OrganizationUnitRoleItemDto>(
                Math.Max(totalCount - (roles.Count - items.Count), 0),
                items);
        }

        /// <summary>
        /// 批量添加角色到组织单元
        /// </summary>
        [Authorize(AdminPermissions.OrganizationUnitActions.ManageMembers)]
        public async Task AddRolesAsync(UpdateOrganizationUnitMembersInput input)
        {
            await EnsureIdsNotEmptyAsync(input.Ids, "请先选择要添加的角色");

            foreach (var roleId in input.Ids.Distinct())
            {
                await _organizationUnitManager.AddRoleToOrganizationUnitAsync(roleId, input.OrganizationUnitId);
            }

            await SaveChangesAsync();
        }

        /// <summary>
        /// 批量从组织单元移除角色
        /// </summary>
        [Authorize(AdminPermissions.OrganizationUnitActions.ManageMembers)]
        public async Task RemoveRolesAsync(UpdateOrganizationUnitMembersInput input)
        {
            await EnsureIdsNotEmptyAsync(input.Ids, "请先选择要移除的角色");

            foreach (var roleId in input.Ids.Distinct())
            {
                await _organizationUnitManager.RemoveRoleFromOrganizationUnitAsync(roleId, input.OrganizationUnitId);
            }

            await SaveChangesAsync();
        }

        /// <summary>同一父级下不允许重名，重名会让使用者无法区分两个机构</summary>
        private async Task EnsureNameNotDuplicatedAsync(string displayName, Guid? parentId, Guid? excludeId = null)
        {
            var siblings = await _organizationUnitRepository.GetChildrenAsync(parentId);

            var duplicated = siblings.Any(x =>
                x.Id != excludeId
                && string.Equals(x.DisplayName, displayName, StringComparison.OrdinalIgnoreCase));

            if (duplicated)
            {
                throw new UserFriendlyException($"同级下已存在名为“{displayName}”的机构");
            }
        }

        /// <summary>ABP 在请求结束时也会统一提交，这里提前落库以便后续校验读到最新数据</summary>
        private Task SaveChangesAsync() => CurrentUnitOfWork?.SaveChangesAsync() ?? Task.CompletedTask;

        private static Task EnsureIdsNotEmptyAsync(Guid[] ids, string message)
        {
            if (ids is null || ids.Length == 0)
            {
                throw new UserFriendlyException(message);
            }

            return Task.CompletedTask;
        }

        private static string? NormalizeFilter(string? filter) => filter.IsNullOrWhiteSpace() ? null : filter!.Trim();

        /// <summary>角色列表的分页与过滤在内存里完成：仓储的角色查询不支持关键字</summary>
        private static PagedResultDto<OrganizationUnitRoleItemDto> PageRoles(List<IdentityRole> roles, GetOrganizationUnitMembersInput input)
        {
            var filter = NormalizeFilter(input.Filter);

            var filtered = filter is null
                ? roles
                : roles.Where(x => x.Name.Contains(filter, StringComparison.OrdinalIgnoreCase)).ToList();

            var items = filtered
                .Skip(input.SkipCount)
                .Take(input.MaxResultCount)
                .Select(MapToRoleDto)
                .ToList();

            return new PagedResultDto<OrganizationUnitRoleItemDto>(filtered.Count, items);
        }

        /// <summary>
        /// 构建树形结构
        /// </summary>
        private List<OrganizationUnitDto> BuildTree(List<OrganizationUnitDto> allUnits, Guid? parentId)
        {
            var result = new List<OrganizationUnitDto>();

            foreach (var unit in allUnits.Where(u => u.ParentId == parentId))
            {
                unit.Children = BuildTree(allUnits, unit.Id);
                result.Add(unit);
            }

            // Code 由 ABP 按层级生成（如 00001.00002），排序即为层级顺序
            return result.OrderBy(x => x.Code, StringComparer.Ordinal).ToList();
        }

        private static OrganizationUnitDto MapToDto(OrganizationUnit organizationUnit) => new()
        {
            Id = organizationUnit.Id,
            ParentId = organizationUnit.ParentId,
            DisplayName = organizationUnit.DisplayName,
            Code = organizationUnit.Code,
            CreationTime = organizationUnit.CreationTime,
            Children = new List<OrganizationUnitDto>()
        };

        private static OrganizationUnitMemberDto MapToMemberDto(IdentityUser user) => new()
        {
            Id = user.Id,
            UserName = user.UserName ?? string.Empty,
            Name = user.Name,
            Surname = user.Surname,
            Email = user.Email,
            PhoneNumber = user.PhoneNumber,
            IsActive = user.IsActive
        };

        private static OrganizationUnitRoleItemDto MapToRoleDto(IdentityRole role) => new()
        {
            Id = role.Id,
            Name = role.Name ?? string.Empty,
            IsStatic = role.IsStatic,
            IsDefault = role.IsDefault
        };
    }
}
