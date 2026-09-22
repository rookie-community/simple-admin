using System;
using System.ComponentModel.DataAnnotations;

namespace Admin.Web.Models;

/// <summary>
/// 重置密码表单（只读展示用户名，只提交新密码）。
/// </summary>
public class ResetPasswordFormDto
{
    public Guid Id { get; set; }

    public string UserName { get; set; } = string.Empty;
}

/// <summary>
/// 重置密码的提交输入。两次输入在服务端比对，避免只靠前端校验被绕过。
/// </summary>
public class ResetPasswordInput
{
    [Required(ErrorMessage = "缺少用户 Id")]
    public Guid? Id { get; set; }

    [Required(ErrorMessage = "请填写新密码")]
    [StringLength(32, MinimumLength = 6, ErrorMessage = "密码长度需为 6 到 32 个字符")]
    public string NewPassword { get; set; } = string.Empty;

    [Required(ErrorMessage = "请再次输入新密码")]
    public string ConfirmPassword { get; set; } = string.Empty;
}
