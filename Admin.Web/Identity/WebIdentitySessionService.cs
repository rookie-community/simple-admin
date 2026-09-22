using System.Collections.Concurrent;
using Microsoft.AspNetCore.Http;
using Volo.Abp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Guids;
using Volo.Abp.Identity;
using Volo.Abp.Timing;
using IdentityUser = Volo.Abp.Identity.IdentityUser;

namespace Admin.Web.Identity;

/// <summary>
/// Web 自管会话记录（A.5）。
/// 背景：社区版框架只有 IdentitySession 实体/仓储/清理器，**没有任何组件在登录时写会话**
/// （记录逻辑在 Pro 的登录流程里）。要真正拥有"在线会话 + 强制下线"，必须自管：
///   1. 登录/注册成功 → 写一条 IdentitySession，并把它绑定为 HttpOnly Cookie；
///   2. 每请求由 <see cref="WebIdentitySessionMiddleware"/> 校验 Cookie 绑定的会话仍存在，
///      不存在（管理员强制下线）即登出并回登录页；
///   3. 节流式刷新 LastAccessed（60s 内不重复写库）。
/// </summary>
public class WebIdentitySessionService : ITransientDependency
{
    /// <summary>会话绑定 Cookie 名。</summary>
    public const string CookieName = "admin_session_id";

    private readonly IIdentitySessionRepository _sessionRepository;
    private readonly IGuidGenerator _guidGenerator;
    private readonly IClock _clock;

    /// <summary>LastAccessed 节流表（进程内；sessionId → 上次写库时间）。</summary>
    private static readonly ConcurrentDictionary<string, DateTime> LastTouchMap = new();

    public WebIdentitySessionService(
        IIdentitySessionRepository sessionRepository,
        IGuidGenerator guidGenerator,
        IClock clock)
    {
        _sessionRepository = sessionRepository;
        _guidGenerator = guidGenerator;
        _clock = clock;
    }

    /// <summary>
    /// 登录/注册成功后记录会话并绑定 Cookie。返回会话 Cookie 值（SessionId）。
    /// </summary>
    public virtual async Task<string> CreateAsync(IdentityUser user, HttpContext httpContext)
    {
        var sessionId = _guidGenerator.Create().ToString("N");

        var session = new IdentitySession(
            _guidGenerator.Create(),
            sessionId,
            ResolveDevice(httpContext),
            ResolveDeviceInfo(httpContext),
            user.Id,
            user.TenantId,
            clientId: null,
            ipAddresses: httpContext.Connection.RemoteIpAddress?.ToString(),
            signedIn: _clock.Now);

        await _sessionRepository.InsertAsync(session, autoSave: true);

        httpContext.Response.Cookies.Append(
            CookieName,
            sessionId,
            new CookieOptions
            {
                Path = "/",
                HttpOnly = true,
                Secure = httpContext.Request.IsHttps,
                SameSite = SameSiteMode.Lax
            });

        return sessionId;
    }

    /// <summary>按绑定 Cookie 里的 SessionId 查当前会话；不存在即已被强制下线或未绑定。</summary>
    public virtual Task<IdentitySession?> FindByCookieValueAsync(string? sessionId)
    {
        if (string.IsNullOrWhiteSpace(sessionId))
        {
            return Task.FromResult<IdentitySession?>(null);
        }

        return _sessionRepository.FindAsync(sessionId);
    }

    /// <summary>节流式刷新最近访问时间（60s 内不重复写库）。</summary>
    public virtual async Task TouchAsync(IdentitySession session)
    {
        var now = _clock.Now;

        if (LastTouchMap.TryGetValue(session.SessionId, out var last) && now - last < TimeSpan.FromSeconds(60))
        {
            return;
        }

        LastTouchMap[session.SessionId] = now;
        PruneThrottleMap(now);

        session.UpdateLastAccessedTime(now);
        await _sessionRepository.UpdateAsync(session, autoSave: true);
    }

    /// <summary>删除会话记录（注销/强制下线共用）。</summary>
    public virtual Task DeleteAsync(IdentitySession session)
    {
        LastTouchMap.TryRemove(session.SessionId, out _);
        return _sessionRepository.DeleteAsync(session, autoSave: true);
    }

    /// <summary>注销/被下线时清理绑定 Cookie。</summary>
    public virtual void RemoveCookie(HttpContext httpContext)
    {
        httpContext.Response.Cookies.Delete(CookieName, new CookieOptions { Path = "/" });
    }

    /// <summary>从 UA 粗提设备类型（社区版框架没有现成实现，够管理页展示用）。</summary>
    private static string ResolveDevice(HttpContext httpContext)
    {
        var ua = httpContext.Request.Headers.UserAgent.ToString();

        if (ua.Contains("Windows", StringComparison.OrdinalIgnoreCase)) return "Windows";
        if (ua.Contains("Android", StringComparison.OrdinalIgnoreCase)) return "Android";
        if (ua.Contains("iPhone", StringComparison.OrdinalIgnoreCase) ||
            ua.Contains("iPad", StringComparison.OrdinalIgnoreCase) ||
            ua.Contains("iOS", StringComparison.OrdinalIgnoreCase)) return "iOS";
        if (ua.Contains("Mac OS", StringComparison.OrdinalIgnoreCase) ||
            ua.Contains("Macintosh", StringComparison.OrdinalIgnoreCase)) return "MacOS";
        if (ua.Contains("Linux", StringComparison.OrdinalIgnoreCase) ||
            ua.Contains("X11", StringComparison.OrdinalIgnoreCase)) return "Linux";

        return "Unknown";
    }

    private static string? ResolveDeviceInfo(HttpContext httpContext)
    {
        var ua = httpContext.Request.Headers.UserAgent.ToString();

        if (string.IsNullOrWhiteSpace(ua))
        {
            return null;
        }

        // DeviceInfo 列长度为 256（见迁移快照 AbpSessions.DeviceInfo）
        return ua.Length <= 256 ? ua : ua[..256];
    }

    private static void PruneThrottleMap(DateTime now)
    {
        if (LastTouchMap.Count < 1024)
        {
            return;
        }

        foreach (var kv in LastTouchMap)
        {
            if (now - kv.Value > TimeSpan.FromHours(1))
            {
                LastTouchMap.TryRemove(kv.Key, out _);
            }
        }
    }
}
