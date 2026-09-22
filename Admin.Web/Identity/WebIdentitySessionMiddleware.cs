using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Volo.Abp.Identity.AspNetCore;
using IdentityConstants = Microsoft.AspNetCore.Identity.IdentityConstants;
using IdentityUser = Volo.Abp.Identity.IdentityUser;

namespace Admin.Web.Identity;

/// <summary>
/// 每请求会话校验中间件（A.5「强制下线」的执行端）。
/// 已认证请求必须携带有效的会话绑定 Cookie（<see cref="WebIdentitySessionService.CookieName"/>）；
/// 会话记录不存在（管理员强制下线/注销清理）即登出并回登录页。
/// 位置：UseDynamicClaims 之后、UseAuthorization 之前。
/// </summary>
public class WebIdentitySessionMiddleware
{
    private readonly RequestDelegate _next;

    public WebIdentitySessionMiddleware(RequestDelegate next)
    {
        _next = next;
    }

    public async Task InvokeAsync(
        HttpContext context,
        WebIdentitySessionService sessionService,
        SignInManager<IdentityUser> signInManager)
    {
        // 只约束 Cookie 认证的浏览器会话；Bearer/API 客户端（OpenIddict 验证）不走会话绑定
        if (context.User.Identity?.IsAuthenticated != true
            || !string.Equals(context.User.Identity.AuthenticationType, IdentityConstants.ApplicationScheme, StringComparison.Ordinal))
        {
            await _next(context);
            return;
        }

        var sessionId = context.Request.Cookies[WebIdentitySessionService.CookieName];
        var session = await sessionService.FindByCookieValueAsync(sessionId);

        if (session == null)
        {
            // 已认证但会话不存在：可能被强制下线、旧 Cookie 残留或服务端数据被清理
            sessionService.RemoveCookie(context);
            await signInManager.SignOutAsync();

            var logger = context.RequestServices.GetRequiredService<ILoggerFactory>()
                .CreateLogger<WebIdentitySessionMiddleware>();
            logger.LogInformation("会话已失效（被强制下线或记录不存在），已登出：{Path}", context.Request.Path);

            if (string.Equals(context.Request.Headers.XRequestedWith, "XMLHttpRequest", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            context.Response.Redirect("/Account/Login");
            return;
        }

        await sessionService.TouchAsync(session);

        await _next(context);
    }
}

/// <summary>管道注册扩展。</summary>
public static class WebIdentitySessionApplicationBuilderExtensions
{
    public static IApplicationBuilder UseWebIdentitySessions(this IApplicationBuilder app)
    {
        return app.UseMiddleware<WebIdentitySessionMiddleware>();
    }
}
