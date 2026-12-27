using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;

namespace Admin.Security;

// ======================================================================
// 运维类管理能力（Web 管理页与桌面端共用）：
//  - 声明类型管理（ABP 社区版无 IIdentityClaimTypeAppService，自研薄层 + 仓储直调）
//  - 全局安全日志（ABP 社区版无 IIdentitySecurityLogAppService）
//  - 后台作业队列（AbpBackgroundJobs 表的队列管理）
// ======================================================================

public class AdminClaimTypeDto
{
    public Guid Id { get; set; }

    public string Name { get; set; } = string.Empty;

    public bool Required { get; set; }

    public bool IsStatic { get; set; }

    public string? Regex { get; set; }

    public string? RegexDescription { get; set; }

    public string? Description { get; set; }

    public string ValueType { get; set; } = string.Empty;
}

public class GetAdminClaimTypesInput : PagedAndSortedResultRequestDto
{
    public string? Filter { get; set; }
}

public class SaveAdminClaimTypeInput
{
    [Required]
    [StringLength(256)]
    public string Name { get; set; } = string.Empty;

    public bool Required { get; set; }

    [StringLength(512)]
    public string? Regex { get; set; }

    [StringLength(256)]
    public string? RegexDescription { get; set; }

    [StringLength(512)]
    public string? Description { get; set; }

    /// <summary>IdentityClaimValueType 名称（String/Int/Boolean/DateTime）；无法识别时按 String 处理。</summary>
    [StringLength(32)]
    public string? ValueType { get; set; }
}

public class AdminSecurityLogDto
{
    public Guid Id { get; set; }

    public DateTime CreationTime { get; set; }

    public string? Identity { get; set; }

    public string? Action { get; set; }

    public Guid? UserId { get; set; }

    public string? UserName { get; set; }

    public string? TenantName { get; set; }

    public string? ClientId { get; set; }

    public string? ClientIpAddress { get; set; }

    public string? BrowserInfo { get; set; }

    public string? CorrelationId { get; set; }
}

public class GetAdminSecurityLogsInput : PagedAndSortedResultRequestDto
{
    public string? UserName { get; set; }

    public string? Identity { get; set; }

    public string? Action { get; set; }

    public DateTime? StartTime { get; set; }

    public DateTime? EndTime { get; set; }
}

public class AdminBackgroundJobDto
{
    public Guid Id { get; set; }

    public string JobName { get; set; } = string.Empty;

    public string JobArgs { get; set; } = string.Empty;

    public int TryCount { get; set; }

    public DateTime CreationTime { get; set; }

    public DateTime NextTryTime { get; set; }

    public DateTime? LastTryTime { get; set; }

    public bool IsAbandoned { get; set; }
}

public class GetAdminBackgroundJobsInput : PagedResultRequestDto
{
    public string? JobName { get; set; }

    /// <summary>null=全部；false=待执行（含重试中）；true=已放弃。</summary>
    public bool? IsAbandoned { get; set; }
}

public interface IAdminOpsAppService : IApplicationService
{
    // 声明类型
    Task<PagedResultDto<AdminClaimTypeDto>> GetClaimTypesAsync(GetAdminClaimTypesInput input);

    Task<AdminClaimTypeDto> CreateClaimTypeAsync(SaveAdminClaimTypeInput input);

    Task<AdminClaimTypeDto> UpdateClaimTypeAsync(Guid id, SaveAdminClaimTypeInput input);

    Task DeleteClaimTypeAsync(Guid id);

    // 全局安全日志
    Task<PagedResultDto<AdminSecurityLogDto>> GetSecurityLogsAsync(GetAdminSecurityLogsInput input);

    // 后台作业队列
    Task<PagedResultDto<AdminBackgroundJobDto>> GetBackgroundJobsAsync(GetAdminBackgroundJobsInput input);

    Task RetryBackgroundJobAsync(Guid id);

    Task DeleteBackgroundJobAsync(Guid id);
}
