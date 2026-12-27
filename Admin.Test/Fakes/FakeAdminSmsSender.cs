using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Admin.Security;

namespace Admin.Test.Fakes;

/// <summary>
/// 测试用短信发送器（替换默认实现的日志输出）。
/// 记录每个手机号收到的短信内容，便于断言手机确认验证码。
/// 线程安全：测试按方法级并行执行，按手机号（唯一号码）隔离数据。
/// </summary>
public class FakeAdminSmsSender : IAdminSmsSender
{
    private static readonly ConcurrentDictionary<string, ConcurrentQueue<string>> Messages = new();

    /// <summary>取出指定手机号最近一条短信里的验证码。</summary>
    public static string? FindCode(string phoneNumber)
    {
        if (!Messages.TryGetValue(phoneNumber, out var queue))
        {
            return null;
        }

        var text = queue.LastOrDefault();
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        // 取最后一个 6 位数字段
        var matches = Regex.Matches(text, @"(?<!\d)(\d{6})(?!\d)");
        return matches.Count > 0 ? matches[^1].Groups[1].Value : null;
    }

    public static void Clear(string phoneNumber) => Messages.TryRemove(phoneNumber, out _);

    public Task SendAsync(string phoneNumber, string text)
    {
        Messages.GetOrAdd(phoneNumber, _ => new ConcurrentQueue<string>()).Enqueue(text);
        return Task.CompletedTask;
    }
}
