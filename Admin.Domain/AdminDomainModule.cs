using Admin.MultiTenancy;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Volo.Abp.AuditLogging;
using Volo.Abp.BackgroundJobs;
using Volo.Abp.BlobStoring.Database;
using Volo.Abp.Caching;
using Volo.Abp.Emailing;
using Volo.Abp.FeatureManagement;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.MultiTenancy;
using Volo.Abp.OpenIddict;
using Volo.Abp.PermissionManagement.Identity;
using Volo.Abp.PermissionManagement.OpenIddict;
using Volo.Abp.Security.Encryption;
using Volo.Abp.SettingManagement;
using Volo.Abp.TenantManagement;

namespace Admin;

[DependsOn(
    typeof(AdminDomainSharedModule),
    typeof(AbpAuditLoggingDomainModule),
    typeof(AbpCachingModule),
    typeof(AbpBackgroundJobsDomainModule),
    typeof(AbpFeatureManagementDomainModule),
    typeof(AbpPermissionManagementDomainIdentityModule),
    typeof(AbpPermissionManagementDomainOpenIddictModule),
    typeof(AbpSettingManagementDomainModule),
    typeof(AbpEmailingModule),
    typeof(AbpIdentityDomainModule),
    typeof(AbpOpenIddictDomainModule),
    typeof(AbpTenantManagementDomainModule),
    typeof(BlobStoringDatabaseDomainModule)
    )]
public class AdminDomainModule : AbpModule
{
    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        var configuration = context.Services.GetConfiguration();

        Configure<AbpMultiTenancyOptions>(options =>
        {
            options.IsEnabled = MultiTenancyConsts.IsEnabled;
        });

        // 邮件发送器由配置驱动（不再依赖 #if DEBUG 编译开关）：
        //  - Email:IsEnabled = true  → 使用 ABP 默认的真实邮件发送器（需要 SMTP 配置）
        //  - Email:IsEnabled = false → 替换为 NullEmailSender，仅记录日志、不真正发信
        // Development 环境的 appsettings 里显式配置为 false，保持既有“不发信”行为不变；
        // 若未配置该项，则默认按 false（安全兜底，避免误发信）。
        var isEmailEnabled = configuration.GetValue<bool?>("Email:IsEnabled") ?? false;
        if (!isEmailEnabled)
        {
            context.Services.Replace(ServiceDescriptor.Singleton<IEmailSender, NullEmailSender>());
        }

        // 设置值加密口令外置（FR-2.2 / 设计 M3 语义）：
        // ABP 10.6 中不存在独立的 AbpSettingEncryptionOptions——IsEncrypted=true 的设置值由
        // SettingEncryptionService 委托 IStringEncryptionService 加解密，口令取自
        // AbpStringEncryptionOptions.DefaultPassPhrase（Volo.Abp.Security.Encryption）。
        // 口令来源（均属 secrets 体系，不硬编码、不改动 appsettings 现值）：
        //   1) SettingEncryption:PassPhrase（设置加密专用口令，优先）；
        //   2) StringEncryption:DefaultPassPhrase（缺省回退，与框架字符串加密同源）。
        // 两者都未配置时保持 ABP 默认行为（框架默认口令），保证测试环境零配置可跑。
        var settingPassPhrase = configuration["SettingEncryption:PassPhrase"];
        var passPhrase = !string.IsNullOrWhiteSpace(settingPassPhrase)
            ? settingPassPhrase
            : configuration["StringEncryption:DefaultPassPhrase"];

        if (!string.IsNullOrWhiteSpace(passPhrase))
        {
            Configure<AbpStringEncryptionOptions>(options =>
            {
                options.DefaultPassPhrase = passPhrase;
            });
        }
    }
}
