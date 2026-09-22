using Microsoft.Extensions.DependencyInjection;
using Volo.Abp.Account;
using Volo.Abp.FeatureManagement;
using Volo.Abp.Identity;
using Volo.Abp.Modularity;
using Volo.Abp.PermissionManagement;
using Volo.Abp.SettingManagement;
using Volo.Abp.TenantManagement;
using Volo.Abp.VirtualFileSystem;

namespace Admin;

[DependsOn(
    typeof(AdminApplicationContractsModule),
    typeof(AbpPermissionManagementHttpApiClientModule),
    typeof(AbpFeatureManagementHttpApiClientModule),
    typeof(AbpAccountHttpApiClientModule),
    typeof(AbpIdentityHttpApiClientModule),
    typeof(AbpTenantManagementHttpApiClientModule),
    typeof(AbpSettingManagementHttpApiClientModule)
)]
public class AdminHttpApiClientModule : AbpModule
{
    public const string RemoteServiceName = "Default";

    public override void ConfigureServices(ServiceConfigurationContext context)
    {
        // 动态生成 HTTP 客户端代理：基于 AdminApplicationContractsModule 程序集在运行时通过
        // AddHttpClientProxies 创建，无需也不依赖任何 generate-proxy.json（B-1 修复说明：
        // 原先 csproj 中声明的 **\*generate-proxy.json EmbeddedResource 已删除，因本项目从不生成该文件）。
        context.Services.AddHttpClientProxies(
            typeof(AdminApplicationContractsModule).Assembly,
            RemoteServiceName
        );

        // 注册本程序集的嵌入资源虚拟文件集。当前模块无嵌入资源，此调用为无害 no-op，
        // 保留以符合 ABP 客户端模块标准模板（如将来加入嵌入资源会自动生效）。
        Configure<AbpVirtualFileSystemOptions>(options =>
        {
            options.FileSets.AddEmbedded<AdminHttpApiClientModule>();
        });
    }
}
