using Admin.Permissions;
using Microsoft.AspNetCore.Authorization;
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Volo.Abp.Application.Dtos;
using Volo.Abp.Application.Services;
using Volo.Abp.AuditLogging;

namespace Admin.AuditLogs
{
    [Authorize(AdminPermissions.AuditLogs)]
    public class AuditLogAppService : ApplicationService, IAuditLogAppService
    {
        private readonly IAuditLogRepository _auditLogRepository;

        public AuditLogAppService(IAuditLogRepository auditLogRepository)
        {
            _auditLogRepository = auditLogRepository;
        }

        public async Task<AuditLogDto> GetDetailAsync(Guid id, CancellationToken cancellationToken = default)
        {
            // 详情需要 Actions（方法调用链与入参），列表页不需要，因此这里显式带出关联数据
            var auditLog = await _auditLogRepository.GetAsync(id, includeDetails: true, cancellationToken: cancellationToken);

            return ObjectMapper.Map<AuditLog, AuditLogDto>(auditLog);
        }

        public async Task<PagedResultDto<AuditLogDto>> GetListAsync(GetAuditLogListInput input, CancellationToken cancellationToken = default)
        {
            if (input.Sorting.IsNullOrWhiteSpace())
            {
                input.Sorting = nameof(AuditLog.ExecutionTime) + " DESC";
            }

            var auditLogs = await _auditLogRepository.GetListAsync(input.Sorting,
                                                                   input.MaxResultCount,
                                                                   input.SkipCount,
                                                                   startTime: input.StartTime,
                                                                   endTime: input.EndTime,
                                                                   userName: input.UserName,
                                                                   url: input.Url,
                                                                   minExecutionDuration: input.MinDuration,
                                                                   maxExecutionDuration: input.MaxDuration,
                                                                   httpMethod: input.HttpMethod,
                                                                   httpStatusCode: input.HttpStatusCode,
                                                                   applicationName: input.ApplicationName,
                                                                   clientIpAddress: input.ClientIpAddress,
                                                                   hasException: input.HasException,
                                                                   cancellationToken: cancellationToken);

            var totalCount = await _auditLogRepository.GetCountAsync(startTime: input.StartTime,
                                                                   endTime: input.EndTime,
                                                                   userName: input.UserName,
                                                                   url: input.Url,
                                                                   minExecutionDuration: input.MinDuration,
                                                                   maxExecutionDuration: input.MaxDuration,
                                                                   httpMethod: input.HttpMethod,
                                                                   httpStatusCode: input.HttpStatusCode,
                                                                   applicationName: input.ApplicationName,
                                                                   clientIpAddress: input.ClientIpAddress,
                                                                   hasException: input.HasException,
                                                                   cancellationToken: cancellationToken);

            return new PagedResultDto<AuditLogDto>(totalCount, ObjectMapper.Map<List<AuditLog>, List<AuditLogDto>>(auditLogs));
        }
    }
}
