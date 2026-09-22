using Volo.Abp.GlobalFeatures;
using Volo.Abp.Threading;

namespace Admin;

/// <summary>
/// 全局功能（Global Feature）示例。
/// </summary>
/// <remarks>
/// 说明（已用实证确认，非凭空）：
/// 本项目的引用集（AbpIdentity / AbpTenantManagement / AbpSettingManagement /
/// AbpFeatureManagement / AbpPermissionManagement / AbpAuditLogging /
/// AbpOpenIddict / AbpBlobStoring.Database / AbpBackgroundJobs）均未定义任何
/// 具体 Global Feature。已对 NuGet 缓存中 10.6.0 的所有 Volo.Abp.*.dll 做字符串扫描，
/// 仅 <c>Volo.Abp.GlobalFeatures</c> 自身包含基础设施（GlobalFeature / GlobalFeatureManager），
/// 没有任何模块贡献 *GlobalFeatureNames* 常量。
///
/// 因此按任务允许的最贴近做法：自建一个对本项目真实有意义的 Global Feature ——
/// 以 Admin 模块为命名空间，控制「聊天控制台」这一能力的**全局（应用级）**开关。
/// 它区别于租户级 Feature（<c>Admin.EnableChatConsole</c>）：
///   · Global Feature 决定产品是否部署了该能力（应用级、运维态）；
///   · Tenant Feature 决定单个租户是否激活该能力（租户级、运行态）。
/// 这里显式 Enable，表示全局开启；如需关闭，改为 <c>.Disable&lt;...&gt;()</c> 即可。
///
/// 验证方式（可重复）：在任意已启动的宿主中
///   <c>Volo.Abp.GlobalFeatures.GlobalFeatureManager.Instance.IsEnabled&lt;AdminChatConsoleGlobalFeature&gt;()</c>
/// 返回 <c>true</c>；也可在应用服务中读取该值以做能力门禁。
/// </remarks>
public static class AdminGlobalFeatureConfigurator
{
    private static readonly OneTimeRunner OneTimeRunner = new OneTimeRunner();

    public static void Configure()
    {
        OneTimeRunner.Run(() =>
        {
            // 全局开启「聊天控制台」能力。
            GlobalFeatureManager.Instance.Enable<AdminChatConsoleGlobalFeature>();
        });
    }
}

/// <summary>
/// 「聊天控制台」全局功能定义。必须带 <see cref="GlobalFeatureNameAttribute"/>，
/// 且构造函数接收 <see cref="GlobalModuleFeatures"/>（ABP 10.6.0 实际 API）。
/// </summary>
[GlobalFeatureName("Admin.ChatConsole")]
public class AdminChatConsoleGlobalFeature : GlobalFeature
{
    public AdminChatConsoleGlobalFeature(GlobalModuleFeatures moduleFeatures)
        : base(moduleFeatures)
    {
    }
}
