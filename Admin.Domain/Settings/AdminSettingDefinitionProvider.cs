using Microsoft.Extensions.Logging;
using System;
using Volo.Abp.Emailing;
using Volo.Abp.Settings;

namespace Admin.Settings;

/// <summary>
/// Admin 设置定义（集中定义入口，US-D1）。
///
/// 铁律（Q1 裁决）：ABP Emailing 模块已内置全部 9 个邮件设置定义
/// （<see cref="EmailSettingNames"/>，<c>Abp.Mailing.*</c>，由框架 EmailingSettingDefinitionProvider 定义），
/// 本类<b>禁止</b> <c>context.Add</c> 同名定义（会抛 "A setting has already been registered"）。
/// 只做"属性补齐"：<c>context.GetOrNull</c> 取出既有定义后按需修改属性
/// （如 SmtpPassword.IsEncrypted=true）；仅当 GetOrNull 返回 null（框架未来移除）才兜底 Add。
/// </summary>
public class AdminSettingDefinitionProvider : SettingDefinitionProvider
{
    // SettingDefinitionProvider 可能由静态定义同步器经非 DI 路径激活，构造注入不可靠；
    // 兜底分支在正常情况下不应触发（ABP 10.6 内置 9 项齐全），日志仅作诊断提示。
    private static readonly ILogger Logger = new LoggerFactory().CreateLogger<AdminSettingDefinitionProvider>();

    public override void Define(ISettingDefinitionContext context)
    {
        // 邮件 9 项：全部只复用框架内建定义（禁止同名 Add），仅补齐必要属性
        ComplementEmailingSetting(context, EmailSettingNames.DefaultFromAddress);
        ComplementEmailingSetting(context, EmailSettingNames.DefaultFromDisplayName);
        ComplementEmailingSetting(context, EmailSettingNames.Smtp.Host);
        ComplementEmailingSetting(context, EmailSettingNames.Smtp.Port);
        ComplementEmailingSetting(context, EmailSettingNames.Smtp.UserName);
        ComplementEmailingSetting(
            context,
            EmailSettingNames.Smtp.Password,
            definition =>
            {
                // D4：SMTP 密码加密落库；且永不下发客户端
                definition.IsEncrypted = true;
                definition.IsVisibleToClients = false;
            });
        ComplementEmailingSetting(context, EmailSettingNames.Smtp.Domain);
        ComplementEmailingSetting(context, EmailSettingNames.Smtp.EnableSsl);
        ComplementEmailingSetting(context, EmailSettingNames.Smtp.UseDefaultCredentials);
    }

    /// <summary>
    /// 取出框架内建设置定义并做属性补齐；定义缺失（框架未来移除）时才兜底注册空定义并告警。
    /// </summary>
    private static void ComplementEmailingSetting(
        ISettingDefinitionContext context,
        string name,
        Action<SettingDefinition>? configure = null)
    {
        var definition = context.GetOrNull(name);

        if (definition == null)
        {
            Logger.LogWarning(
                "内建邮件设置 {SettingName} 未由框架注册（预期 ABP Emailing 内置 9 项齐全），已兜底创建空定义。",
                name);

            definition = new SettingDefinition(name);
            context.Add(definition);
        }

        configure?.Invoke(definition);
    }
}
