using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using Volo.Abp.DependencyInjection;

namespace Admin.Security;

/// <summary>
/// 默认短信发送实现：未配置短信服务商时仅写日志（开发/演示环境便于取验证码）。
/// 生产环境请注册同接口的真实实现（阿里云 / 腾讯云短信等）替换本类。
/// </summary>
public class AdminSmsSender : IAdminSmsSender, ITransientDependency
{
    private readonly Microsoft.Extensions.Logging.ILogger<AdminSmsSender> _logger;

    public AdminSmsSender(Microsoft.Extensions.Logging.ILogger<AdminSmsSender> logger)
    {
        _logger = logger;
    }

    public virtual Task SendAsync(string phoneNumber, string text)
    {
        _logger.LogWarning(
            "[开发模式] 未接入短信服务商，短信仅记录日志。手机号：{PhoneNumber}；内容：{Text}",
            phoneNumber, text);

        return Task.CompletedTask;
    }
}
