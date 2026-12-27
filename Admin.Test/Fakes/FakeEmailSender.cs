using System.Collections.Concurrent;
using System.Net.Mail;
using System.Text.RegularExpressions;
using Volo.Abp.Emailing;

namespace Admin.Test.Fakes;

/// <summary>
/// 测试用邮件发送器（替换默认实现，避免真实 SMTP 外发）。
/// 记录每个收件人收到的邮件正文，便于断言邮箱确认验证码等内容。
/// 线程安全：测试按方法级并行执行，按收件人（唯一邮箱）隔离数据。
/// </summary>
public class FakeEmailSender : IEmailSender
{
    private static readonly ConcurrentDictionary<string, ConcurrentQueue<string>> Bodies = new();

    /// <summary>取出指定收件人最近一封邮件正文里的 6 位验证码。</summary>
    public static string? FindCode(string to)
    {
        if (!Bodies.TryGetValue(to, out var queue))
        {
            return null;
        }

        var body = queue.LastOrDefault();
        if (string.IsNullOrEmpty(body))
        {
            return null;
        }

        // 取最后一个 6 位数字段：正文里用户名/邮箱可能自带连续数字，验证码在正文末尾附近
        var matches = Regex.Matches(body, @"(?<!\d)(\d{6})(?!\d)");
        return matches.Count > 0 ? matches[^1].Groups[1].Value : null;
    }

    public static void Clear(string to) => Bodies.TryRemove(to, out _);

    public Task SendAsync(string to, string? subject, string? body, bool isBodyHtml = true, AdditionalEmailSendingArgs? additionalEmailSendingArgs = null)
    {
        Record(to, body);
        return Task.CompletedTask;
    }

    public Task SendAsync(string from, string to, string? subject, string? body, bool isBodyHtml = true, AdditionalEmailSendingArgs? additionalEmailSendingArgs = null)
    {
        Record(to, body);
        return Task.CompletedTask;
    }

    public Task SendAsync(MailMessage mail, bool normalize = true)
    {
        foreach (var to in mail.To.Select(x => x.Address))
        {
            Record(to, mail.Body);
        }

        return Task.CompletedTask;
    }

    public Task QueueAsync(string to, string subject, string body, bool isBodyHtml = true, AdditionalEmailSendingArgs? additionalEmailSendingArgs = null)
    {
        Record(to, body);
        return Task.CompletedTask;
    }

    public Task QueueAsync(string from, string to, string subject, string body, bool isBodyHtml = true, AdditionalEmailSendingArgs? additionalEmailSendingArgs = null)
    {
        Record(to, body);
        return Task.CompletedTask;
    }

    private static void Record(string to, string? body)
    {
        Bodies.GetOrAdd(to, _ => new ConcurrentQueue<string>()).Enqueue(body ?? string.Empty);
    }
}
