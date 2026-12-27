using System.Security.Claims;
using Admin.Security;
using Microsoft.AspNetCore.Identity;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.Domain.Repositories;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.SecurityLog;

namespace Admin.Test.Security;

/// <summary>
/// 运维类管理服务（IAdminOpsAppService）集成测试：真实读写数据库。
/// 覆盖：声明类型 CRUD、全局安全日志筛选、后台作业队列列表/重试/删除。
/// </summary>
[TestClass]
public class OpsAppServiceTests : AdminTestBase
{
    private readonly IAdminOpsAppService _ops;
    private readonly IIdentityClaimTypeRepository _claimTypeRepository;
    private readonly IIdentitySecurityLogRepository _securityLogRepository;
    private readonly IRepository<BackgroundJobRecord, Guid> _jobRepository;
    private readonly IGuidGenerator _guidGenerator;

    public OpsAppServiceTests()
    {
        _ops = GetRequiredService<IAdminOpsAppService>();
        _claimTypeRepository = GetRequiredService<IIdentityClaimTypeRepository>();
        _securityLogRepository = GetRequiredService<IIdentitySecurityLogRepository>();
        _jobRepository = GetRequiredService<IRepository<BackgroundJobRecord, Guid>>();
        _guidGenerator = GetRequiredService<IGuidGenerator>();
    }

    [TestMethod]
    public async Task ClaimType_Should_Create_Update_And_Delete()
    {
        var name = "itest_claim_" + Guid.NewGuid().ToString("N")[..8];
        Guid? createdId = null;
        try
        {
            var created = await _ops.CreateClaimTypeAsync(new SaveAdminClaimTypeInput
            {
                Name = name,
                Required = true,
                ValueType = "Int",
                Description = "原始说明"
            });
            createdId = created.Id;

            Assert.AreEqual(name, created.Name);
            Assert.IsTrue(created.Required);
            Assert.IsFalse(created.IsStatic);
            Assert.AreEqual("Int", created.ValueType);

            var list = await _ops.GetClaimTypesAsync(new GetAdminClaimTypesInput { Filter = name, MaxResultCount = 10 });
            Assert.AreEqual(1, list.TotalCount, "按名称过滤应只返回 1 条。");
            Assert.AreEqual(name, list.Items[0].Name);

            var updated = await _ops.UpdateClaimTypeAsync(created.Id, new SaveAdminClaimTypeInput
            {
                Name = name,
                Required = false,
                ValueType = "String",
                Description = "更新后的说明"
            });
            Assert.IsFalse(updated.Required);
            Assert.AreEqual("String", updated.ValueType);
            Assert.AreEqual("更新后的说明", updated.Description);

            await _ops.DeleteClaimTypeAsync(created.Id);
            createdId = null;

            var afterDelete = await _ops.GetClaimTypesAsync(new GetAdminClaimTypesInput { Filter = name, MaxResultCount = 10 });
            Assert.AreEqual(0, afterDelete.TotalCount, "删除后应查不到该声明类型。");
        }
        finally
        {
            if (createdId != null)
            {
                await _claimTypeRepository.DeleteAsync(createdId.Value, autoSave: true);
            }
        }
    }

    [TestMethod]
    public async Task SecurityLogs_Should_Filter_By_UserName()
    {
        var userName = "itest_log_user_" + Guid.NewGuid().ToString("N")[..8];
        var otherUserName = "itest_log_other_" + Guid.NewGuid().ToString("N")[..8];

        var mine = new IdentitySecurityLog(_guidGenerator, new SecurityLogInfo
        {
            ApplicationName = "Admin",
            Identity = userName,
            Action = "ItestOpsAction",
            UserName = userName,
            TenantName = string.Empty,
            ClientId = "Admin_App",
            CorrelationId = "itest",
            ClientIpAddress = "127.0.0.1",
            BrowserInfo = "itest-browser",
            CreationTime = DateTime.Now
        });
        var other = new IdentitySecurityLog(_guidGenerator, new SecurityLogInfo
        {
            ApplicationName = "Admin",
            Identity = otherUserName,
            Action = "ItestOpsAction",
            UserName = otherUserName,
            TenantName = string.Empty,
            ClientId = "Admin_App",
            CorrelationId = "itest",
            ClientIpAddress = "127.0.0.1",
            BrowserInfo = "itest-browser",
            CreationTime = DateTime.Now
        });

        await _securityLogRepository.InsertAsync(mine, autoSave: true);
        await _securityLogRepository.InsertAsync(other, autoSave: true);

        try
        {
            var result = await _ops.GetSecurityLogsAsync(new GetAdminSecurityLogsInput
            {
                UserName = userName,
                MaxResultCount = 10
            });

            Assert.AreEqual(1, result.TotalCount, "按用户名过滤应只命中 1 条。");
            Assert.AreEqual(userName, result.Items[0].UserName);
            Assert.AreEqual("ItestOpsAction", result.Items[0].Action);
            Assert.AreEqual("127.0.0.1", result.Items[0].ClientIpAddress);
        }
        finally
        {
            await _securityLogRepository.DeleteAsync(mine, autoSave: true);
            await _securityLogRepository.DeleteAsync(other, autoSave: true);
        }
    }

    [TestMethod]
    public async Task BackgroundJob_Should_List_Retry_And_Delete()
    {
        var jobName = "ItestJob_" + Guid.NewGuid().ToString("N")[..8];
        var job = new BackgroundJobRecord(Guid.NewGuid())
        {
            ApplicationName = "Admin",
            JobName = jobName,
            JobArgs = "{\"value\":1}",
            TryCount = 2,
            CreationTime = DateTime.Now.AddMinutes(-5),
            NextTryTime = DateTime.Now.AddMinutes(10),
            LastTryTime = DateTime.Now.AddMinutes(-1),
            IsAbandoned = true
        };
        await _jobRepository.InsertAsync(job, autoSave: true);

        try
        {
            var listed = await _ops.GetBackgroundJobsAsync(new GetAdminBackgroundJobsInput
            {
                JobName = jobName,
                MaxResultCount = 10
            });
            Assert.AreEqual(1, listed.TotalCount, "按作业名过滤应只命中 1 条。");
            Assert.IsTrue(listed.Items[0].IsAbandoned, "初始应为已放弃状态。");

            await _ops.RetryBackgroundJobAsync(job.Id);

            var afterRetry = await _ops.GetBackgroundJobsAsync(new GetAdminBackgroundJobsInput
            {
                JobName = jobName,
                MaxResultCount = 10
            });
            Assert.AreEqual(1, afterRetry.TotalCount);
            Assert.IsFalse(afterRetry.Items[0].IsAbandoned, "重试后应取消放弃标记。");
            Assert.AreEqual(0, afterRetry.Items[0].TryCount, "重试后重试次数应清零。");

            await _ops.DeleteBackgroundJobAsync(job.Id);

            var afterDelete = await _ops.GetBackgroundJobsAsync(new GetAdminBackgroundJobsInput
            {
                JobName = jobName,
                MaxResultCount = 10
            });
            Assert.AreEqual(0, afterDelete.TotalCount, "删除后作业应不在队列中。");
        }
        finally
        {
            // 若断言失败，兜底清理
            var stored = await _jobRepository.FindAsync(job.Id);
            if (stored != null)
            {
                await _jobRepository.DeleteAsync(stored, autoSave: true);
            }
        }
    }
}
