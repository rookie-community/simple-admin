using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Quartz;
using Volo.Abp.AuditLogging;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Timing;
using Volo.Abp.Uow;

namespace Admin.Jobs
{
    /// <summary>
    /// 审计日志留存清理作业（C.1b）：
    /// 按配置 AuditLog:RetentionDays（天，默认 90）删除过期的审计日志主表记录。
    /// AbpAuditLogActions / AbpEntityChanges 外键为 OnDelete Cascade，
    /// AbpEntityPropertyChanges 又级联于 AbpEntityChanges，
    /// 因此删除 AbpAuditLogs 主行即可由数据库级联清空全部子表数据，无需手工清理子表。
    /// </summary>
    [DisallowConcurrentExecution]
    public class AuditLogCleanupJob : IJob, ITransientDependency
    {
        /// <summary>单批删除上限，避免单事务过大。</summary>
        public const int MaxBatchSize = 500;

        private readonly IAuditLogRepository _auditLogRepository;
        private readonly IConfiguration _configuration;
        private readonly IClock _clock;
        private readonly IUnitOfWorkManager _unitOfWorkManager;
        private readonly ILogger<AuditLogCleanupJob> _logger;

        public AuditLogCleanupJob(
            IAuditLogRepository auditLogRepository,
            IConfiguration configuration,
            IClock clock,
            IUnitOfWorkManager unitOfWorkManager,
            ILogger<AuditLogCleanupJob> logger)
        {
            _auditLogRepository = auditLogRepository;
            _configuration = configuration;
            _clock = clock;
            _unitOfWorkManager = unitOfWorkManager;
            _logger = logger;
        }

        public async Task Execute(IJobExecutionContext context)
        {
            // 留存天数：配置缺失时默认 90；配置 <= 0 视为未启用清理
            var retentionDays = _configuration.GetValue("AuditLog:RetentionDays", 90);
            if (retentionDays <= 0)
            {
                _logger.LogInformation("[AuditLogCleanupJob] 清理未启用（AuditLog:RetentionDays={RetentionDays}），跳过执行", retentionDays);
                return;
            }

            var cutoff = _clock.Now.AddDays(-retentionDays);

            try
            {
                var total = 0;

                // 作业非应用服务，ABP 不会自动开 UoW，这里显式开启一个独立工作单元
                using (var uow = _unitOfWorkManager.Begin(requiresNew: true))
                {
                    while (true)
                    {
                        // 只按 ExecutionTime 条件取一批（不含详情，避免无谓的联表加载）
                        var batch = await _auditLogRepository.GetListAsync(
                            maxResultCount: MaxBatchSize,
                            endTime: cutoff);

                        if (batch.Count == 0)
                        {
                            break;
                        }

                        // 每批即时落库，保证循环能取到“下一批”，事务粒度可控
                        await _auditLogRepository.DeleteManyAsync(batch, autoSave: true);
                        total += batch.Count;

                        // 批量小于上限说明已取完，避免多查一次数据库
                        if (batch.Count < MaxBatchSize)
                        {
                            break;
                        }
                    }

                    await uow.CompleteAsync();
                }

                _logger.LogInformation(
                    "[AuditLogCleanupJob] 审计日志清理完成：截止 {Cutoff:yyyy-MM-dd HH:mm:ss}（留存 {RetentionDays} 天），共删除 {Total} 条",
                    cutoff, retentionDays, total);
            }
            catch (Exception ex)
            {
                // 记录失败明细后继续抛出，交由 Quartz 标记本次触发失败
                _logger.LogError(ex, "[AuditLogCleanupJob] 审计日志清理作业执行失败（截止时间 {Cutoff:yyyy-MM-dd HH:mm:ss}）", cutoff);
                throw;
            }
        }
    }
}
