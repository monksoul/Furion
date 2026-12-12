// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace Furion.Tests.CustomAuthPlugin;

/// <summary>
/// 注册插件自己的身份验证与测试端点
/// </summary>
public sealed class CustomAuthPluginModule : IFurionModule
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        context.Services.AddDistributedMemoryCache();
        context.Services.AddSession(options =>
        {
            options.Cookie.Name = "furion-plugin-session";
            options.IdleTimeout = TimeSpan.FromMinutes(5);
        });
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        context.App.UseSession();
        context.App.Use(AuthenticateAsync);
        context.App.MapGet("/auth/cookie/login", LoginCookieAsync);
        context.App.MapGet("/auth/cookie/me", MeCookieAsync);
        context.App.MapGet("/auth/session/login", LoginSessionAsync);
        context.App.MapGet("/auth/session/me", MeSessionAsync);
        context.App.MapGet("/auth/jwt/token", IssueJwtAsync);
        context.App.MapGet("/auth/jwt/me", MeJwtAsync);
    }

    /// <summary>
    /// 按 <c>Cookie</c> 与 <c>JWT</c> 解析登录态
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="next">后续请求委托</param>
    /// <returns>处理任务</returns>
    private static async Task AuthenticateAsync(HttpContext context, RequestDelegate next)
    {
        var authorization = context.Request.Headers.Authorization.ToString();
        if (authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            var userName = await PluginAuthDefaults.ValidateTokenAsync(authorization["Bearer ".Length..].Trim());
            if (userName is not null)
            {
                context.Items["jwt-user"] = userName;
            }
        }

        if (context.Request.Cookies.TryGetValue(PluginAuthDefaults.CookieName, out var cookieToken))
        {
            var userName = await PluginAuthDefaults.ValidateTokenAsync(cookieToken);
            if (userName is not null)
            {
                context.Items["cookie-user"] = userName;
            }
        }

        await next(context);
    }

    /// <summary>
    /// 写入 <c>Cookie</c> 登录态
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>处理任务</returns>
    private static async Task LoginCookieAsync(HttpContext context)
    {
        var token = PluginAuthDefaults.CreateToken(PluginAuthDefaults.UserName(context));
        context.Response.Cookies.Append(PluginAuthDefaults.CookieName, token, CookieOptions());
        await context.Response.WriteAsync("cookie-login", context.RequestAborted);
    }

    /// <summary>
    /// 读取 <c>Cookie</c> 登录态
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>处理任务</returns>
    private static async Task MeCookieAsync(HttpContext context)
    {
        if (context.Items["cookie-user"] is not string userName)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        await context.Response.WriteAsync(userName, context.RequestAborted);
    }

    /// <summary>
    /// 写入 <c>Session</c> 登录态
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>处理任务</returns>
    private static async Task LoginSessionAsync(HttpContext context)
    {
        context.Session.SetString("user", PluginAuthDefaults.UserName(context));
        await context.Response.WriteAsync("session-login", context.RequestAborted);
    }

    /// <summary>
    /// 读取 <c>Session</c> 登录态
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>处理任务</returns>
    private static async Task MeSessionAsync(HttpContext context)
    {
        var userName = context.Session.GetString("user");
        if (string.IsNullOrEmpty(userName))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        await context.Response.WriteAsync(userName, context.RequestAborted);
    }

    /// <summary>
    /// 签发 <c>JWT</c>
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>处理任务</returns>
    private static async Task IssueJwtAsync(HttpContext context)
    {
        var token = PluginAuthDefaults.CreateToken(PluginAuthDefaults.UserName(context));
        await context.Response.WriteAsync(token, context.RequestAborted);
    }

    /// <summary>
    /// 读取 <c>JWT</c> 登录态
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <returns>处理任务</returns>
    private static async Task MeJwtAsync(HttpContext context)
    {
        if (context.Items["jwt-user"] is not string userName)
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        await context.Response.WriteAsync(userName, context.RequestAborted);
    }

    /// <summary>
    /// 创建插件 <c>Cookie</c> 选项
    /// </summary>
    /// <returns>Cookie 选项</returns>
    private static CookieOptions CookieOptions() => new()
    {
        HttpOnly = true,
        SameSite = SameSiteMode.Lax,
        Path = "/"
    };
}
