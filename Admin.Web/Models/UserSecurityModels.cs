namespace Admin.Web.Models;

/// <summary>用户声明整体保存输入（ClaimsJson 为 JSON 数组：[{type,value}]）。</summary>
public class UserSaveClaimsInput
{
    public Guid UserId { get; set; }

    public string ClaimsJson { get; set; } = "[]";
}

/// <summary>用户组织单元整体保存输入（Ids 为逗号分隔的 Guid）。</summary>
public class UserSaveOrganizationUnitsInput
{
    public Guid UserId { get; set; }

    public string Ids { get; set; } = string.Empty;
}

/// <summary>管理员解绑用户外部登录输入。</summary>
public class UserRemoveLoginInput
{
    public Guid UserId { get; set; }

    public string LoginProvider { get; set; } = string.Empty;

    public string ProviderKey { get; set; } = string.Empty;
}

/// <summary>管理员注销用户会话输入。</summary>
public class UserSessionActionInput
{
    public Guid UserId { get; set; }

    public string SessionId { get; set; } = string.Empty;
}
