using System.Linq;
using System.Threading.Tasks;
using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Emailing;
using Volo.Abp.SettingManagement;
using Volo.Abp.Settings;

namespace Admin.Test.Settings;

/// <summary>
/// 设置项往返集成测试：真实读写数据库。
/// 覆盖：写入一个全局设置 → 经 ISettingProvider 读回一致 → 库内 AbpSettings 表存在对应行 → 清理。
/// 选用 ABP 内建的邮件 Smtp.Host 设置定义（非加密），避免与既有 Smtp.Password 加密用例相互干扰。
/// </summary>
[TestClass]
public class SettingIntegrationTests : AdminTestBase
{
    private readonly ISettingManager _settingManager;
    private readonly ISettingProvider _settingProvider;
    private readonly ISettingRepository _settingRepository;

    public SettingIntegrationTests()
    {
        _settingManager = GetRequiredService<ISettingManager>();
        _settingProvider = GetRequiredService<ISettingProvider>();
        _settingRepository = GetRequiredService<ISettingRepository>();
    }

    [TestMethod]
    public async Task Setting_Should_Write_And_ReadBack_From_Database()
    {
        const string settingName = EmailSettingNames.Smtp.Host;
        const string expected = "smtp.itest.example";

        // 1) 写入（全局 Provider：G）
        await _settingManager.SetGlobalAsync(settingName, expected);

        // 2) 经设置体系读回应与写入一致
        var readBack = await _settingProvider.GetOrNullAsync(settingName);
        Assert.AreEqual(expected, readBack, "ISettingProvider 读回应与写入一致。");

        // 3) 库内原始行存在且值一致（证明真实落库）
        var row = await _settingRepository.FindAsync(settingName, GlobalSettingValueProvider.ProviderName, null);
        Assert.IsNotNull(row, "AbpSettings 表应存在该全局设置行。");
        Assert.AreEqual(expected, row!.Value, "库内设置值应与写入一致。");

        // 4) 清理：删除测试写入的记录（幂等，保证重复执行稳定）
        var stored = await _settingRepository.GetListAsync(GlobalSettingValueProvider.ProviderName, null);
        var created = stored.FirstOrDefault(s => s.Name == settingName);
        if (created != null)
        {
            await _settingRepository.DeleteAsync(created);
        }
    }
}
