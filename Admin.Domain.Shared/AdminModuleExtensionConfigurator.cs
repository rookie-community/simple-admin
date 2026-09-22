using System.ComponentModel.DataAnnotations;
using Volo.Abp.Identity;
using Volo.Abp.ObjectExtending;
using Volo.Abp.Threading;

namespace Admin;

public static class AdminModuleExtensionConfigurator
{
    private static readonly OneTimeRunner OneTimeRunner = new OneTimeRunner();

    public static void Configure()
    {
        OneTimeRunner.Run(() =>
        {
            ConfigureExistingProperties();
            ConfigureExtraProperties();
        });
    }

    private static void ConfigureExistingProperties()
    {
        /* You can change max lengths for properties of the
         * entities defined in the modules used by your application.
         *
         * Example: Change user and role name max lengths

           AbpUserConsts.MaxNameLength = 99;
           IdentityRoleConsts.MaxNameLength = 99;

         * Notice: It is not suggested to change property lengths
         * unless you really need it. Go with the standard values wherever possible.
         *
         * If you are using EF Core, you will need to run the add-migration command after your changes.
         */
    }

    private static void ConfigureExtraProperties()
    {
        // 为 Identity 模块的用户实体扩展一个「昵称（NickName）」字段。
        //
        // 关键点：ABP 的实体扩展属性默认存放在既有实体的 ExtraProperties JSON 列中，
        // 并不会新增数据库列，因此**无需新增 EF 迁移**。
        // 实证：AdminDbContextModelSnapshot.cs 中 IdentityUser 等聚合根已存在
        //   b.Property<string>("ExtraProperties").HasColumnType("nvarchar(max)")
        // 的列；本示例未调用 MapEfCoreProperty（映射见 AdminEfCoreEntityExtensionMappings，
        // 保持不动），故模型不变、无待生成迁移。
        //
        // 验证方式（可重复）：
        //   1) 新增/编辑用户时通过 IdentityUser 的 ExtraProperties["NickName"] 读写；
        //      例如应用服务中 user.SetProperty("NickName", "xxx") 后保存到库，
        //      再次取回 user.GetProperty<string>("NickName") 应为所写值。
        //   2) 运行 `dotnet ef migrations has-pending-model-changes`
        //      （在 Admin.EntityFrameworkCore 项目）应返回「无待处理模型变更」。
        ObjectExtensionManager.Instance
            .Modules()
            .ConfigureIdentity(identity =>
            {
                identity.ConfigureUser(user =>
                {
                    user.AddOrUpdateProperty<string>(
                        "NickName",
                        property =>
                        {
                            // 仅做长度上限 32 的校验，**刻意不加 RequiredAttribute**。
                            //
                            // 教训（实测踩过）：给 IdentityUser 的扩展属性加 RequiredAttribute 后，
                            // ABP 会在所有 IdentityUser 写入路径上做必填校验，导致既有接口立即回归——
                            // /Admin/Users/Update 直接返回 {"code":1,"msg":"The NickName field is required."}，
                            // 权限回归套件（verify-permissions.js）因此从 45/45 掉到 39/4。
                            // 扩展属性是「附加能力」，不应改变既有写入契约；确需必填时，
                            // 必须同步改造所有入口 DTO/表单并有测试覆盖。
                            property.Attributes.Add(new StringLengthAttribute(32));
                        });
                });
            });
    }
}
