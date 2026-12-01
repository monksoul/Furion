// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules.Activation;
using Furion.Plugins.Manifest;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;
using Furion.Web.Responses;

namespace Furion.Tests;

/// <summary>
/// 插件边界业务异常的问题响应测试
/// </summary>
/// <remarks>
/// 插件异常按端点归属插件拼接完整错误码。
/// 插件归属请求的普通异常按未处理异常归因，宿主请求的普通异常不被本边界吞掉。
/// </remarks>
public sealed class FurionPluginExceptionBoundaryTests
{
    /// <summary>
    /// 验证插件业务异常写成问题响应并归属插件
    /// </summary>
    [Test]
    public async Task FurionException_IsMappedToProblemEnvelope()
    {
        var context = CreateContext();
        context.SetEndpoint(new Endpoint(
            requestDelegate: null,
            new EndpointMetadataCollection(new FurionPluginEndpointMetadata("demo")),
            "demo"));
        var middleware = new FurionPluginExceptionBoundaryMiddleware(_ => throw new DemoConflictException());

        await middleware.InvokeAsync(context);

        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status409Conflict);
        await Assert.That(context.Response.ContentType).StartsWith("application/problem+json");
        var body = await ReadBodyAsync(context);
        await Assert.That(body).Contains("\"code\":\"demo.name_conflict\"");
        await Assert.That(body).Contains("\"pluginId\":\"demo\"");
        await Assert.That(body).Contains("\"field\":\"name\"");
    }

    /// <summary>
    /// 验证宿主请求的业务异常不被本边界吞掉
    /// </summary>
    /// <remarks>
    /// 宿主端点的 <see cref="FurionException" /> 交给宿主异常处理，不按插件响应改写。
    /// </remarks>
    [Test]
    public async Task FurionException_OnHostRequest_IsNotHandled()
    {
        var context = CreateContext();
        var middleware = new FurionPluginExceptionBoundaryMiddleware(_ => throw new DemoConflictException());

        await Assert.That(() => middleware.InvokeAsync(context)).ThrowsExactly<DemoConflictException>();
    }

    /// <summary>
    /// 验证端点未归属时按插件中间件前缀归因
    /// </summary>
    [Test]
    public async Task PluginId_FallsBackToMiddlewarePrefix()
    {
        var context = CreateContext();
        context.Request.Path = "/furion/demo/orders";
        var table = new FurionPluginPipelineTable();
        table.Set("demo", FurionPluginMountSlot.Plugin, FurionDefaults.RoutePrefix, []);
        var middleware = new FurionPluginExceptionBoundaryMiddleware(_ => throw new DemoConflictException(), table);

        await middleware.InvokeAsync(context);

        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status409Conflict);
        await Assert.That(await ReadBodyAsync(context)).Contains("\"pluginId\":\"demo\"");
    }

    /// <summary>
    /// 验证插件归属请求的普通异常按未处理异常写成问题响应
    /// </summary>
    /// <remarks>
    /// 响应只回统一错误码与插件标识，不回显异常消息与堆栈。
    /// </remarks>
    [Test]
    public async Task NonFurionException_OnPluginRequest_IsMappedToUnhandledEnvelope()
    {
        var context = CreateContext();
        context.SetEndpoint(new Endpoint(
            requestDelegate: null,
            new EndpointMetadataCollection(new FurionPluginEndpointMetadata("demo")),
            "demo"));
        var middleware = new FurionPluginExceptionBoundaryMiddleware(_ => throw new InvalidOperationException("secret internal detail"));

        await middleware.InvokeAsync(context);

        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status500InternalServerError);
        var body = await ReadBodyAsync(context);
        await Assert.That(body).Contains("\"code\":\"plugin.unhandled_exception\"");
        await Assert.That(body).Contains("\"pluginId\":\"demo\"");
        await Assert.That(body).DoesNotContain("secret internal detail");
    }

    /// <summary>
    /// 验证宿主请求的普通异常不被本边界处理
    /// </summary>
    [Test]
    public async Task NonFurionException_OnHostRequest_IsNotHandled()
    {
        var context = CreateContext();
        var middleware = new FurionPluginExceptionBoundaryMiddleware(_ => throw new InvalidOperationException("boom"));

        await Assert.That(() => middleware.InvokeAsync(context)).ThrowsExactly<InvalidOperationException>();
    }

    /// <summary>
    /// 创建带内存响应体的请求上下文
    /// </summary>
    /// <returns>HTTP 上下文</returns>
    private static DefaultHttpContext CreateContext()
    {
        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        return context;
    }

    /// <summary>
    /// 读取响应体文本
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>响应体文本</returns>
    private static async Task<string> ReadBodyAsync(HttpContext context, CancellationToken cancellationToken = default)
    {
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body, leaveOpen: true);
        return await reader.ReadToEndAsync(cancellationToken);
    }

    /// <summary>
    /// 测试用资源冲突异常
    /// </summary>
    private sealed class DemoConflictException : FurionException
    {
        /// <summary>
        /// 初始化资源冲突异常
        /// </summary>
        public DemoConflictException()
            : base("name_conflict", "The name is already taken.", details: FurionResourceDenial.Conflict("name"))
        {
        }
    }
}
