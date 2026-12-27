using System.ComponentModel.DataAnnotations;

namespace Admin.Web.Models;

public class LoginViewModel
{
    [Required(ErrorMessage = "请输入用户名或邮箱")]
    public string UserNameOrEmailAddress { get; set; } = string.Empty;

    [Required(ErrorMessage = "请输入密码")]
    [DataType(DataType.Password)]
    public string Password { get; set; } = string.Empty;

    public bool RememberMe { get; set; }

    // 预留字段：多租户/语言切换尚未启用
    public string? Tenant { get; set; }

    public string Language { get; set; } = "zh-Hans";

    /// <summary>当前上下文是否允许自助注册（Abp.Account.IsSelfRegistrationEnabled），用于登录页显隐注册入口。</summary>
    public bool SelfRegistrationEnabled { get; set; } = true;

    /// <summary>已启用的第三方登录方式（ExternalProviders 配置节）。</summary>
    public List<ExternalProviderOption> ExternalProviders { get; set; } = new();

    /// <summary>第三方登录回调带出的错误提示。</summary>
    public string? ExternalError { get; set; }
}

/// <summary>第三方登录按钮项。</summary>
public class ExternalProviderOption
{
    public string Name { get; set; } = string.Empty;

    public string DisplayName { get; set; } = string.Empty;
}

/// <summary>邮箱验证页（未验证邮箱无法登录时进入）。</summary>
public class VerifyEmailViewModel
{
    public string Email { get; set; } = string.Empty;

    public string? Tenant { get; set; }
}
