namespace Admin.Features;

/// <summary>
/// Admin 业务 Feature 名称常量（统一 <c>Admin.*</c> 前缀，与 ABP 内置 FeatureNames 天然不冲突）。
/// 定义集中在 <see cref="AdminFeatureDefinitionProvider"/>（US-D1）。
/// </summary>
public static class AdminFeatures
{
    /// <summary>Feature 分组名。</summary>
    public const string GroupName = "Admin";

    /// <summary>是否启用聊天控制台（演示入口，bool 型，默认 false）。</summary>
    public const string EnableChatConsole = GroupName + ".EnableChatConsole";
}
