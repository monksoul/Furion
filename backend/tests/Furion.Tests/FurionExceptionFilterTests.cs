// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using Furion.Web.Endpoints;
using Furion.Web.Responses;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 业务异常到问题详情响应的过滤器测试
/// </summary>
/// <remarks>
/// 业务异常带资源冲突细节时回写 409，带受保护细节时回写 403，其余回写 400。
/// 错误码前面拼上归属插件标识，异常没带归属时按端点元数据补齐。
/// 不是业务异常的不接管，留给后续中间件处理。
/// </remarks>
public sealed class FurionExceptionFilterTests
{
    /// <summary>
    /// 验证资源冲突细节回写 409 并拼接插件错误码
    /// </summary>
    [Test]
    public async Task OnExceptionAsync_ConflictDetails_WritesConflictWithNamespacedCode()
    {
        var context = CreateContext(new TestBusinessException("user.exists", FurionResourceDenial.Conflict("username"), "furion-identity"));

        await new FurionExceptionFilter().OnExceptionAsync(context);

        await Assert.That(context.ExceptionHandled).IsTrue();
        var result = (await Assert.That(context.Result).IsTypeOf<ObjectResult>())!;
        await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status409Conflict);
        await Assert.That(result.ContentTypes).Contains("application/problem+json");
        var payload = Serialize(result);
        await Assert.That(payload).Contains("furion-identity.user.exists");
        await Assert.That(payload).Contains("\"details\":{\"field\":\"username\"}");
    }

    /// <summary>
    /// 验证受保护细节回写 403
    /// </summary>
    [Test]
    public async Task OnExceptionAsync_ForbiddenDetails_WritesForbidden()
    {
        var context = CreateContext(new TestBusinessException("role.protected", FurionResourceDenial.Forbidden("role"), "furion-identity"));

        await new FurionExceptionFilter().OnExceptionAsync(context);

        var result = (await Assert.That(context.Result).IsTypeOf<ObjectResult>())!;
        await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status403Forbidden);
    }

    /// <summary>
    /// 验证无结构化细节的业务异常回写 400
    /// </summary>
    [Test]
    public async Task OnExceptionAsync_PlainBusinessException_WritesBadRequest()
    {
        var context = CreateContext(new TestBusinessException("import.failed", details: null, sourcePluginId: "acme-jobs"));

        await new FurionExceptionFilter().OnExceptionAsync(context);

        var result = (await Assert.That(context.Result).IsTypeOf<ObjectResult>())!;
        await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status400BadRequest);
        await Assert.That(Serialize(result)).Contains("acme-jobs.import.failed");
    }

    /// <summary>
    /// 验证反向依赖阻止回写 409 并带依赖字段
    /// </summary>
    [Test]
    public async Task OnExceptionAsync_DependencyBlocked_WritesConflictWithDependentsField()
    {
        var context = CreateContext(FurionPluginDependencyException.BlockedBy("b", ["a", "c"]));

        await new FurionExceptionFilter().OnExceptionAsync(context);

        var result = (await Assert.That(context.Result).IsTypeOf<ObjectResult>())!;
        await Assert.That(result.StatusCode).IsEqualTo(StatusCodes.Status409Conflict);
        var payload = Serialize(result);
        await Assert.That(payload).Contains("\"code\":\"plugin.dependency.blocked_by\"");
        await Assert.That(payload).Contains("\"details\":{\"field\":\"dependents\"}");
    }

    /// <summary>
    /// 验证异常未带归属时取端点元数据
    /// </summary>
    [Test]
    public async Task OnExceptionAsync_NoSourcePlugin_FallsBackToEndpointMetadata()
    {
        var context = CreateContext(new TestBusinessException("import.failed", details: null, sourcePluginId: null));
        context.HttpContext.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new FurionPluginEndpointMetadata("acme-jobs")), "test"));

        await new FurionExceptionFilter().OnExceptionAsync(context);

        await Assert.That(Serialize((await Assert.That(context.Result).IsTypeOf<ObjectResult>())!)).Contains("acme-jobs.import.failed");
    }

    /// <summary>
    /// 验证框架自身异常保留框架固定码，不拼插件前缀
    /// </summary>
    [Test]
    public async Task OnExceptionAsync_PluginCallException_UsesSourcePluginPrefix()
    {
        var context = CreateContext(FurionPluginCallException.SelfCall("furion-identity"));
        context.HttpContext.SetEndpoint(new Endpoint(null, new EndpointMetadataCollection(new FurionPluginEndpointMetadata("acme-jobs")), "test"));

        await new FurionExceptionFilter().OnExceptionAsync(context);

        var payload = Serialize((await Assert.That(context.Result).IsTypeOf<ObjectResult>())!);
        await Assert.That(payload).Contains("\"code\":\"plugin_call.self_call\"");
        await Assert.That(payload).Contains("\"pluginId\":\"acme-jobs\"");
        await Assert.That(payload).DoesNotContain("\"code\":\"furion-identity.plugin_call.self_call\"");
    }

    /// <summary>
    /// 验证非业务异常不被接管
    /// </summary>
    [Test]
    public async Task OnExceptionAsync_ForeignException_PassesThrough()
    {
        var context = CreateContext(new InvalidOperationException("boom"));

        await new FurionExceptionFilter().OnExceptionAsync(context);

        await Assert.That(context.ExceptionHandled).IsFalse();
        await Assert.That(context.Result).IsNull();
    }

    /// <summary>
    /// 验证身份插件冻结错误码映射到约定状态码
    /// </summary>
    /// <param name="code">身份插件业务短码</param>
    /// <param name="status">约定 HTTP 状态码</param>
    /// <param name="field">冲突或受限字段，为空表示没有字段细节</param>
    [Test]
    [Arguments("user.username_conflict", StatusCodes.Status409Conflict, "username")]
    [Arguments("user.cannot_disable_self", StatusCodes.Status403Forbidden, "isEnabled")]
    [Arguments("user.last_enabled_guard", StatusCodes.Status403Forbidden, "isEnabled")]
    [Arguments("user.cannot_delete_self", StatusCodes.Status403Forbidden, "id")]
    [Arguments("role.name_conflict", StatusCodes.Status409Conflict, "name")]
    [Arguments("role.protected", StatusCodes.Status403Forbidden, "name")]
    [Arguments("role.permissions_protected", StatusCodes.Status403Forbidden, "permissions")]
    [Arguments("role.permission_invalid", StatusCodes.Status400BadRequest, null)]
    [Arguments("role.host_domain_required", StatusCodes.Status403Forbidden, "tenant")]
    [Arguments("user.roles_invalid", StatusCodes.Status400BadRequest, null)]
    [Arguments("tenant.forbidden", StatusCodes.Status403Forbidden, "tenant")]
    [Arguments("role.assignment_escalation", StatusCodes.Status403Forbidden, "roleIds")]
    public async Task OnExceptionAsync_IdentityCodes_WriteProblemJsonStatus(string code, int status, string? field)
    {
        object? details = status switch
        {
            StatusCodes.Status409Conflict => FurionResourceDenial.Conflict(field!),
            StatusCodes.Status403Forbidden => FurionResourceDenial.Forbidden(field!),
            _ => null
        };
        var context = CreateContext(new TestBusinessException(code, details, "furion-identity"));

        await new FurionExceptionFilter().OnExceptionAsync(context);

        var result = (await Assert.That(context.Result).IsTypeOf<ObjectResult>())!;
        await Assert.That(result.StatusCode).IsEqualTo(status);
        await Assert.That(result.ContentTypes).Contains("application/problem+json");
        var payload = Serialize(result);
        await Assert.That(payload).Contains("furion-identity." + code);
        await Assert.That(payload).Contains("\"status\":" + status);
        if (field is not null)
        {
            await Assert.That(payload).Contains("\"field\":\"" + field + "\"");
        }
    }

    /// <summary>
    /// 验证宿主问题详情定制对过滤器输出生效
    /// </summary>
    [Test]
    public async Task OnExceptionAsync_CustomizeProblemDetails_AppliesExtensions()
    {
        using var services = new ServiceCollection()
            .AddProblemDetails(static options => options.CustomizeProblemDetails = static context => context.ProblemDetails.Extensions["marker"] = "custom")
            .BuildServiceProvider();
        var context = CreateContext(new TestBusinessException("user.exists", FurionResourceDenial.Conflict("username"), "furion-identity"));
        context.HttpContext.RequestServices = services;

        await new FurionExceptionFilter().OnExceptionAsync(context);

        var result = (await Assert.That(context.Result).IsTypeOf<ObjectResult>())!;
        var problem = (await Assert.That(result.Value).IsTypeOf<ProblemDetails>())!;
        await Assert.That(problem.Extensions["marker"]).IsEqualTo("custom");
    }

    /// <summary>
    /// 构造异常上下文
    /// </summary>
    /// <param name="exception">待处理异常</param>
    /// <returns>异常上下文</returns>
    private static ExceptionContext CreateContext(Exception exception)
    {
        var actionContext = new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor());
        return new ExceptionContext(actionContext, []) { Exception = exception };
    }

    /// <summary>
    /// 序列化过滤器写出的响应体
    /// </summary>
    /// <param name="result">对象结果</param>
    /// <returns>JSON 文本</returns>
    private static string Serialize(ObjectResult result) => JsonSerializer.Serialize(result.Value, FurionJsonSerializer.PlatformOptions);

    /// <summary>
    /// 异常过滤器测试用的业务异常
    /// </summary>
    /// <remarks>
    /// 继承 <see cref="FurionException" />，携带短码、细节与来源插件标识。
    /// </remarks>
    /// <param name="shortCode">业务短码</param>
    /// <param name="details">结构化细节</param>
    /// <param name="sourcePluginId">抛出方插件标识</param>
    private sealed class TestBusinessException(string shortCode, object? details, string? sourcePluginId)
        : FurionException(shortCode, "boom", null, sourcePluginId, details);
}
