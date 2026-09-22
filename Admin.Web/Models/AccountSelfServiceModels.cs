using System.ComponentModel.DataAnnotations;

namespace Admin.Web.Models;

/// <summary>自助注册（登录页入口）。租户语义与登录一致：留空注册到宿主。</summary>
public class RegisterViewModel
{
    /// <summary>回显当前上下文租户名，宿主侧留空。</summary>
    public string? Tenant { get; set; }

    [Required]
    public string UserName { get; set; } = string.Empty;

    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;

    [Required]
    public string Password { get; set; } = string.Empty;

    [Required]
    public string ConfirmPassword { get; set; } = string.Empty;
}

/// <summary>忘记密码（自助线）：按邮箱发送重置链接。</summary>
public class ForgotPasswordViewModel
{
    /// <summary>回显当前上下文租户名，宿主侧留空。</summary>
    public string? Tenant { get; set; }

    [Required]
    [EmailAddress]
    public string Email { get; set; } = string.Empty;
}

/// <summary>重置密码（邮件链接落地页）。</summary>
public class ResetPasswordViewModel
{
    [Required]
    public Guid UserId { get; set; }

    [Required]
    public string Token { get; set; } = string.Empty;

    /// <summary>仅用于页面回显目标账号。</summary>
    public string? UserName { get; set; }

    [Required]
    public string NewPassword { get; set; } = string.Empty;

    [Required]
    public string ConfirmPassword { get; set; } = string.Empty;
}

/// <summary>登录两步验证：认证器动态码（A.3）。</summary>
public class VerifyTwoFactorCodeInput
{
    [Required]
    public string Code { get; set; } = string.Empty;

    /// <summary>记住此浏览器（后续登录免两步验证）。</summary>
    public bool RememberClient { get; set; }
}

/// <summary>登录两步验证：一次性恢复码（A.3）。</summary>
public class VerifyRecoveryCodeInput
{
    [Required]
    public string Code { get; set; } = string.Empty;
}
