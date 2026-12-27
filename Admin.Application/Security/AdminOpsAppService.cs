using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Admin.Permissions;
using Microsoft.AspNetCore.Authorization;
using Volo.Abp;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Identity;
using Volo.Abp.Linq;

namespace Admin.Security;

/// <summary>
/// 运维类管理能力（Web 管理页与桌面端共用；桌面端经 /api/app/admin-ops 调用）。
/// 权限口径与 Web 管理页保持一致：声明类型、后台作业队列使用 Admin 分组的自定义权限，
/// 安全日志使用 Admin.SecurityLogs。
/// </summary>
public class AdminOpsAppService : ApplicationService, IAdminOpsAppService
{
    private readonly IIdentityClaimTypeRepository _claimTypeRepository;
    private readonly IdentityClaimTypeManager _claimTypeManager;
    private readonly IIdentitySecurityLogRepository _securityLogRepository;
    private readonly IRepository<BackgroundJobRecord, Guid> _jobRepository;
    private readonly IAsyncQueryableExecuter _asyncExecuter;

    public AdminOpsAppService(
        IIdentityClaimTypeRepository claimTypeRepository,
        IdentityClaimTypeManager claimTypeManager,
        IIdentitySecurityLogRepository securityLogRepository,
        IRepository<BackgroundJobRecord, Guid> jobRepository,
        IAsyncQueryableExecuter asyncExecuter)
    {
        _claimTypeRepository = claimTypeRepository;
        _claimTypeManager = claimTypeManager;
        _securityLogRepository = securityLogRepository;
        _jobRepository = jobRepository;
        _asyncExecuter = asyncExecuter;
    }

    // ------------------------------------------------------------------
    // 声明类型管理
    // ------------------------------------------------------------------

    [Authorize(AdminPermissions.ClaimTypes)]
    public virtual async Task<PagedResultDto<AdminClaimTypeDto>> GetClaimTypesAsync(GetAdminClaimTypesInput input)
    {
        var filter = Normalize(input.Filter);
        var maxResultCount = input.MaxResultCount <= 0 ? 100 : input.MaxResultCount;

        var items = await _claimTypeRepository.GetListAsync(
            sorting: "Name",
            maxResultCount: maxResultCount,
            skipCount: input.SkipCount,
            filter: filter);
        var totalCount = await _claimTypeRepository.GetCountAsync(filter);

        return new PagedResultDto<AdminClaimTypeDto>(totalCount, items.Select(MapClaimType).ToList());
    }

    [Authorize(AdminPermissions.ClaimTypeActions.Create)]
    public virtual async Task<AdminClaimTypeDto> CreateClaimTypeAsync(SaveAdminClaimTypeInput input)
    {
        var name = Normalize(input.Name);
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new UserFriendlyException("请填写声明名称");
        }

        var claimType = new IdentityClaimType(
            GuidGenerator.Create(),
            name!,
            required: input.Required,
            isStatic: false,
            regex: Normalize(input.Regex),
            regexDescription: Normalize(input.RegexDescription),
            description: Normalize(input.Description),
            valueType: ParseValueType(input.ValueType));

        // manager 先做名称唯一等业务校验，再由仓储持久化
        await _claimTypeManager.CreateAsync(claimType);
        await _claimTypeRepository.InsertAsync(claimType, autoSave: true);

        return MapClaimType(claimType);
    }

    [Authorize(AdminPermissions.ClaimTypeActions.Update)]
    public virtual async Task<AdminClaimTypeDto> UpdateClaimTypeAsync(Guid id, SaveAdminClaimTypeInput input)
    {
        var claimType = await _claimTypeRepository.GetAsync(id);

        claimType.Description = Normalize(input.Description);
        claimType.Required = input.Required;
        claimType.Regex = Normalize(input.Regex);
        claimType.RegexDescription = Normalize(input.RegexDescription);
        claimType.ValueType = ParseValueType(input.ValueType);

        await _claimTypeManager.UpdateAsync(claimType);

        return MapClaimType(claimType);
    }

    [Authorize(AdminPermissions.ClaimTypeActions.Delete)]
    public virtual async Task DeleteClaimTypeAsync(Guid id)
    {
        var claimType = await _claimTypeRepository.GetAsync(id);
        if (claimType.IsStatic)
        {
            throw new UserFriendlyException("内置声明类型不可删除");
        }

        await _claimTypeManager.DeleteAsync(id);
    }

    // ------------------------------------------------------------------
    // 全局安全日志
    // ------------------------------------------------------------------

    [Authorize(AdminPermissions.SecurityLogs)]
    public virtual async Task<PagedResultDto<AdminSecurityLogDto>> GetSecurityLogsAsync(GetAdminSecurityLogsInput input)
    {
        var userName = Normalize(input.UserName);
        var identity = Normalize(input.Identity);
        var action = Normalize(input.Action);
        var maxResultCount = input.MaxResultCount <= 0 ? 50 : input.MaxResultCount;
        var skipCount = input.SkipCount < 0 ? 0 : input.SkipCount;

        var items = await _securityLogRepository.GetListAsync(
            sorting: "CreationTime DESC",
            maxResultCount: maxResultCount,
            skipCount: skipCount,
            startTime: input.StartTime,
            endTime: input.EndTime,
            userName: userName,
            identity: identity,
            action: action,
            includeDetails: false);

        var totalCount = await _securityLogRepository.GetCountAsync(
            startTime: input.StartTime,
            endTime: input.EndTime,
            userName: userName,
            identity: identity,
            action: action);

        return new PagedResultDto<AdminSecurityLogDto>(
            totalCount,
            items.Select(x => new AdminSecurityLogDto
            {
                Id = x.Id,
                CreationTime = x.CreationTime,
                Identity = x.Identity,
                Action = x.Action,
                UserId = x.UserId,
                UserName = x.UserName,
                TenantName = x.TenantName,
                ClientId = x.ClientId,
                ClientIpAddress = x.ClientIpAddress,
                BrowserInfo = x.BrowserInfo,
                CorrelationId = x.CorrelationId
            }).ToList());
    }

    // ------------------------------------------------------------------
    // 后台作业队列（AbpBackgroundJobs 表）
    // ------------------------------------------------------------------

    [Authorize(AdminPermissions.BackgroundJobs)]
    public virtual async Task<PagedResultDto<AdminBackgroundJobDto>> GetBackgroundJobsAsync(GetAdminBackgroundJobsInput input)
    {
        var jobName = Normalize(input.JobName);
        var maxResultCount = input.MaxResultCount <= 0 ? 30 : input.MaxResultCount;
        var skipCount = input.SkipCount < 0 ? 0 : input.SkipCount;

        var queryable = await _jobRepository.GetQueryableAsync();
        var query = queryable
            .WhereIf(jobName != null, x => x.JobName.Contains(jobName!))
            .WhereIf(input.IsAbandoned.HasValue, x => x.IsAbandoned == input.IsAbandoned!.Value);

        var totalCount = await _asyncExecuter.CountAsync(query);
        var items = await _asyncExecuter.ToListAsync(
            query.OrderByDescending(x => x.CreationTime)
                 .Skip(skipCount)
                 .Take(maxResultCount));

        return new PagedResultDto<AdminBackgroundJobDto>(
            totalCount,
            items.Select(x => new AdminBackgroundJobDto
            {
                Id = x.Id,
                JobName = x.JobName,
                JobArgs = x.JobArgs,
                TryCount = x.TryCount,
                CreationTime = x.CreationTime,
                NextTryTime = x.NextTryTime,
                LastTryTime = x.LastTryTime,
                IsAbandoned = x.IsAbandoned
            }).ToList());
    }

    /// <summary>重试：清零重试计数、取消放弃标记、把下次执行时间拨到现在，让 worker 重新拾取。</summary>
    [Authorize(AdminPermissions.BackgroundJobActions.Retry)]
    public virtual async Task RetryBackgroundJobAsync(Guid id)
    {
        var job = await _jobRepository.GetAsync(id);

        job.TryCount = 0;
        job.IsAbandoned = false;
        job.NextTryTime = Clock.Now;

        await _jobRepository.UpdateAsync(job);
    }

    /// <summary>从队列移除作业（正在执行中的该次执行不受影响）。</summary>
    [Authorize(AdminPermissions.BackgroundJobActions.Delete)]
    public virtual async Task DeleteBackgroundJobAsync(Guid id)
    {
        var job = await _jobRepository.GetAsync(id);
        await _jobRepository.DeleteAsync(job);
    }

    // ------------------------------------------------------------------
    // 内部助手
    // ------------------------------------------------------------------

    private static AdminClaimTypeDto MapClaimType(IdentityClaimType x)
    {
        return new AdminClaimTypeDto
        {
            Id = x.Id,
            Name = x.Name,
            Required = x.Required,
            IsStatic = x.IsStatic,
            Regex = x.Regex,
            RegexDescription = x.RegexDescription,
            Description = x.Description,
            ValueType = x.ValueType.ToString()
        };
    }

    private static string? Normalize(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>值类型解析：无法识别时回退 String（IdentityClaimValueType 默认值）。</summary>
    private static IdentityClaimValueType ParseValueType(string? value)
    {
        return Enum.TryParse<IdentityClaimValueType>(value, ignoreCase: true, out var parsed)
            ? parsed
            : IdentityClaimValueType.String;
    }
}
