using Admin.Web.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Volo.Abp;
using Volo.Abp.Authorization;
using Volo.Abp.Domain.Entities;
using Volo.Abp.Validation;

namespace Admin.Web.Filters;

/// <summary>
/// Admin 管理页统一异常过滤器。
/// 动作声明返回 <see cref="LayuiResult"/>（AJAX 接口）时，异常转成 layui 约定的 JSON 错误；
/// 动作返回视图（表单页 / 详情页）时，渲染 ErrorPage 友好错误页，避免用户在弹层里看到原始异常堆栈。
/// </summary>
public sealed class AdminExceptionFilter : IAsyncActionFilter
{
    private readonly ILoggerFactory _loggerFactory;

    public AdminExceptionFilter(ILoggerFactory loggerFactory)
    {
        _loggerFactory = loggerFactory;
    }

    private const string AdminAreaName = "Admin";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        // 全局注册，仅接管 Admin 区域控制器；其它控制器（登录页、首页等）保持框架默认异常处理
        if (!IsAdminArea(context))
        {
            await next();
            return;
        }

        var executed = await next();

        if (executed.Exception == null || executed.ExceptionHandled)
        {
            return;
        }

        // 响应已开始写出时无法再改写结果，交回框架处理
        if (context.HttpContext.Response.HasStarted)
        {
            return;
        }

        executed.Result = BuildErrorResult(executed.Exception, context);
        executed.ExceptionHandled = true;
    }

    private static bool IsAdminArea(ActionExecutingContext context)
    {
        return string.Equals(
            context.RouteData.Values["area"] as string,
            AdminAreaName,
            StringComparison.OrdinalIgnoreCase);
    }

    private IActionResult BuildErrorResult(Exception exception, ActionExecutingContext context)
    {
        var isJson = ReturnsLayuiResult(context.ActionDescriptor);
        var logger = _loggerFactory.CreateLogger(context.Controller.GetType());
        var (message, code) = MapException(exception, logger, context.HttpContext.Request.Path, isJson);

        return isJson
            ? new JsonResult(LayuiResult.Error(message, code))
            : BuildErrorView(message, context);
    }

    private static (string Message, int Code) MapException(
        Exception exception,
        ILogger logger,
        PathString path,
        bool isJson)
    {
        switch (exception)
        {
            case AbpValidationException ex:
                {
                    var message = string.Join("；", ex.ValidationErrors.Select(e => e.ErrorMessage).Distinct());
                    logger.LogWarning(ex, "参数校验失败：{Message}", message);
                    return (message, 1);
                }
            case AbpAuthorizationException ex:
                logger.LogWarning(ex, "无权访问：{Path}", path);
                return (isJson ? "您没有执行该操作的权限" : "您没有查看该页面的权限", 403);
            case EntityNotFoundException ex:
                logger.LogWarning(ex, isJson ? "记录不存在：{Path}" : "页面数据不存在：{Path}", path);
                return ("记录不存在或已被删除", 1);
            case BusinessException ex:
                logger.LogWarning(ex, "业务异常：{Code}", ex.Code);
                return (ex.Message, 1);
            default:
                logger.LogError(exception, isJson ? "处理请求失败：{Path}" : "渲染页面失败：{Path}", path);
                return ("服务器内部错误，请稍后重试", 1);
        }
    }

    private static ViewResult BuildErrorView(string message, ActionExecutingContext context)
    {
        var tempData = context.HttpContext.RequestServices
            .GetRequiredService<ITempDataDictionaryFactory>()
            .GetTempData(context.HttpContext);

        return new ViewResult
        {
            ViewName = "ErrorPage",
            ViewData = new ViewDataDictionary<string>(new EmptyModelMetadataProvider(), context.ModelState)
            {
                Model = message
            },
            TempData = tempData
        };
    }

    /// <summary>
    /// 动作返回类型为 <see cref="LayuiResult"/>（含 Task / ValueTask 包装）即视为 JSON 接口，
    /// 其余（IActionResult 等）视为页面动作。
    /// </summary>
    private static bool ReturnsLayuiResult(ActionDescriptor actionDescriptor)
    {
        if (actionDescriptor is not ControllerActionDescriptor controllerAction)
        {
            return false;
        }

        var returnType = controllerAction.MethodInfo.ReturnType;

        if (returnType.IsGenericType)
        {
            var definition = returnType.GetGenericTypeDefinition();
            if (definition == typeof(Task<>) || definition == typeof(ValueTask<>))
            {
                returnType = returnType.GetGenericArguments()[0];
            }
        }

        return typeof(LayuiResult).IsAssignableFrom(returnType);
    }
}
