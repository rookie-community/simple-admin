namespace Admin.Permissions
{
    /// <summary>
    /// 权限主体（被授权的对象）类型。
    /// 取值与 ABP 的权限值提供程序一致：角色取 R、用户取 U。
    /// </summary>
    public static class PermissionProviders
    {
        public const string Role = "R";

        public const string User = "U";

        public static bool IsSupported(string? providerName) =>
            string.Equals(providerName, Role, System.StringComparison.OrdinalIgnoreCase)
            || string.Equals(providerName, User, System.StringComparison.OrdinalIgnoreCase);
    }
}
