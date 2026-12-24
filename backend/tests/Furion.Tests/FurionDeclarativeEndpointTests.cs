// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Web.Authentication;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using RequestJsonOptions = Microsoft.AspNetCore.Http.Json.JsonOptions;
using System.Security.Claims;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 声明式端点的绑定、守门与响应测试
/// </summary>
/// <remarks>
/// 清单里声明的端点在启动时被编译成 ASP.NET Core 路由端点。
/// 用例覆盖参数绑定、匿名放行、认证挑战、权限判定与响应包装。
/// 静态文件端点按扩展名推断内容类型，未知扩展名按二进制流回写。
/// </remarks>
public sealed class FurionDeclarativeEndpointTests
{
    /// <summary>
    /// 验证签名端点只加签名元数据且不挂限流策略
    /// </summary>
    /// <remarks>
    /// 签名端点不带限流元数据，限流由宿主或边缘配置。
    /// </remarks>
    [Test]
    public async Task SignedDeclarativeEndpoint_RequiresIpRateLimiting()
    {
        var services = new ServiceCollection().BuildServiceProvider();
        var signed = FurionDeclarativeEndpointFactory.Create(
            "demo",
            new FurionPluginEndpoint { Method = "GET", Path = "/sealed", Handler = "RouteFixtures:ReturnString", Integrity = "hmac-sha256" },
            typeof(RouteFixtures).Assembly,
            services);
        var open = FurionDeclarativeEndpointFactory.Create(
            "demo",
            new FurionPluginEndpoint { Method = "GET", Path = "/open", Handler = "RouteFixtures:ReturnString" },
            typeof(RouteFixtures).Assembly,
            services);

        await Assert.That(signed.Metadata.GetMetadata<FurionRequestSignatureMetadata>()).IsNotNull();
        await Assert.That(signed.Metadata.GetMetadata<EnableRateLimitingAttribute>()).IsNull()
            .Because("traffic policy belongs to the host or edge, not to the plugin kernel");
        await Assert.That(open.Metadata.GetMetadata<EnableRateLimitingAttribute>()).IsNull();
    }

    /// <summary>
    /// 大小写不敏感读取选项
    /// </summary>
    private static readonly JsonSerializerOptions s_readOptions = new(JsonSerializerOptions.Default) { PropertyNameCaseInsensitive = true };

    /// <summary>
    /// 验证空结果包装为 204
    /// </summary>
    [Test]
    public async Task WrapResult_Null_Returns204()
    {
        var result = FurionPluginResultFilter.WrapResult(null);

        await Assert.That(result).IsAssignableTo<IResult>();
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider(), Response = { Body = new MemoryStream() } };
        await ((IResult)result!).ExecuteAsync(context);

        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status204NoContent);
    }

    /// <summary>
    /// 验证 <c>IResult</c>、流与字节数组直通
    /// </summary>
    [Test]
    public async Task WrapResult_DirectPassThroughKinds()
    {
        var endpointResult = Results.Json(new { ok = true });
        using var stream = new MemoryStream([1, 2, 3]);

        await Assert.That(FurionPluginResultFilter.WrapResult(endpointResult)).IsSameReferenceAs(endpointResult);
        await Assert.That(FurionPluginResultFilter.WrapResult(stream)).IsAssignableTo<IResult>();
        await Assert.That(FurionPluginResultFilter.WrapResult(new byte[] { 4, 5, 6 })).IsAssignableTo<IResult>();
    }

    /// <summary>
    /// 验证声明式端点参数绑定失败时写出稳定错误码的问题详情
    /// </summary>
    /// <remarks>
    /// 绑定失败时端点过滤器仍会运行，响应正文改写成与大脑其他错误一致的问题详情。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeclaredEndpoint_BindingFailure_WritesStableProblem(CancellationToken cancellationToken)
    {
        var endpoint = Compile("demo", "/binding", "RouteFixtures:EchoInt", anonymous: true);
        var context = await InvokeEndpointAsync(endpoint, "?id=abc", cancellationToken);

        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status400BadRequest);
        await Assert.That(context.Response.ContentType).Contains("problem+json");
        using var document = await JsonDocument.ParseAsync(context.Response.Body, cancellationToken: cancellationToken);
        await Assert.That(document.RootElement.GetProperty("code").GetString()).IsEqualTo(FurionDefaults.PluginEndpointInvalidRequestCode);
        await Assert.That(document.RootElement.GetProperty("pluginId").GetString()).IsEqualTo("demo");
    }

    /// <summary>
    /// 验证处理器自己返回的 400 不被改写成绑定失败
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeclaredEndpoint_HandlerReturnedBadRequest_IsNotRewritten(CancellationToken cancellationToken)
    {
        var endpoint = Compile("demo", "/custom-bad-request", "RouteFixtures:ReturnCustomBadRequest", anonymous: true);
        var context = await InvokeEndpointAsync(endpoint, string.Empty, cancellationToken);

        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status400BadRequest);
        using var document = await JsonDocument.ParseAsync(context.Response.Body, cancellationToken: cancellationToken);
        await Assert.That(document.RootElement.GetString()).IsEqualTo("custom");
    }

    /// <summary>
    /// 验证请求体无法反序列化时同样写出稳定错误码
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeclaredEndpoint_BodyBindingFailure_WritesStableProblem(CancellationToken cancellationToken)
    {
        var endpoint = FurionDeclarativeEndpointFactory.Create(
            "demo",
            new FurionPluginEndpoint { Method = "POST", Path = "/binding-body", Handler = "RouteFixtures:EchoPayloadName", Anonymous = true },
            typeof(RouteFixtures).Assembly,
            new ServiceCollection().AddLogging().BuildServiceProvider());
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider(),
            Response = { Body = new MemoryStream() }
        };
        context.SetEndpoint(endpoint);
        context.Request.Method = "POST";
        context.Request.ContentType = "application/json";
        context.Request.Body = new MemoryStream("{\"name\":"u8.ToArray());
        await endpoint.RequestDelegate!(context);
        context.Response.Body.Position = 0;

        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status400BadRequest);
        using var document = await JsonDocument.ParseAsync(context.Response.Body, cancellationToken: cancellationToken);
        await Assert.That(document.RootElement.GetProperty("code").GetString()).IsEqualTo(FurionDefaults.PluginEndpointInvalidRequestCode);
    }

    /// <summary>
    /// 验证声明式端点参数绑定成功时仍返回处理器结果
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task DeclaredEndpoint_BoundRequest_ReturnsHandlerResult(CancellationToken cancellationToken)
    {
        var endpoint = Compile("demo", "/binding", "RouteFixtures:EchoInt", anonymous: true);
        var context = await InvokeEndpointAsync(endpoint, "?id=7", cancellationToken);

        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status200OK);
        using var reader = new StreamReader(context.Response.Body);
        await Assert.That(await reader.ReadToEndAsync(cancellationToken)).IsEqualTo("7");
    }

    /// <summary>
    /// 调用已编译的声明式端点
    /// </summary>
    /// <param name="endpoint">已编译端点</param>
    /// <param name="queryString">查询串</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>执行后的 HTTP 上下文</returns>
    private static async Task<HttpContext> InvokeEndpointAsync(RouteEndpoint endpoint, string queryString, CancellationToken cancellationToken)
    {
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider(),
            Response = { Body = new MemoryStream() }
        };
        context.SetEndpoint(endpoint);
        context.Request.Method = "GET";
        context.Request.QueryString = new QueryString(queryString);
        await endpoint.RequestDelegate!(context);
        context.Response.Body.Position = 0;
        return context;
    }

    /// <summary>
    /// 验证字符串与对象裸返回
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task WrapResult_StringAndObject_ReturnedBare(CancellationToken cancellationToken)
    {
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider(), Response = { Body = new MemoryStream() } };
        var stringResult = (IResult)FurionPluginResultFilter.WrapResult("hi")!;
        await stringResult.ExecuteAsync(context);
        await Assert.That(context.Response.ContentType).IsEqualTo("text/plain; charset=utf-8");
        context.Response.Body.Position = 0;
        using (var reader = new StreamReader(context.Response.Body, leaveOpen: true))
        {
            await Assert.That(await reader.ReadToEndAsync(cancellationToken)).IsEqualTo("hi");
        }

        var objectResult = (IResult)FurionPluginResultFilter.WrapResult(new FurionRoutePayload { Name = "obj", Count = 7 })!;
        context.Response.Body.SetLength(0);
        await objectResult.ExecuteAsync(context);
        context.Response.Body.Position = 0;
        var objectBody = await JsonSerializer.DeserializeAsync<FurionRoutePayload>(context.Response.Body, s_readOptions, cancellationToken);
        await Assert.That(objectBody!.Name).IsEqualTo("obj");
        await Assert.That(objectBody.Count).IsEqualTo(7);
    }

    /// <summary>
    /// 验证对象结果使用宿主请求容器里的原生 JSON 选项
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task WrapResult_Object_UsesRequestJsonOptions(CancellationToken cancellationToken)
    {
        var services = new ServiceCollection().AddOptions().AddLogging();
        services.Configure<RequestJsonOptions>(static options => options.SerializerOptions.PropertyNamingPolicy = null);
        using var serviceProvider = services.BuildServiceProvider();
        using var body = new MemoryStream();
        var context = new DefaultHttpContext { RequestServices = serviceProvider, Response = { Body = body } };
        var result = (IResult)FurionPluginResultFilter.WrapResult(new FurionRoutePayload { Name = "obj", Count = 7 })!;

        await result.ExecuteAsync(context);

        body.Position = 0;
        using var document = await JsonDocument.ParseAsync(body, cancellationToken: cancellationToken);
        await Assert.That(document.RootElement.TryGetProperty("Name", out _)).IsTrue();
    }

    /// <summary>
    /// 验证包装工厂后续委托为空时抛出参数空异常
    /// </summary>
    [Test]
    public async Task Wrap_NullNext_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => FurionPluginResultFilter.Wrap(null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("next");
    }

    /// <summary>
    /// 验证非法处理器声明逐项抛出端点异常并给出固定错误码
    /// </summary>
    [Test]
    public async Task Compile_InvalidHandlerDeclarations_ThrowsEndpointException()
    {
        var assembly = typeof(RouteFixtures).Assembly;

        var exception = (await Assert.That(() => Compile("demo", "/echo", "BareName")).ThrowsExactly<FurionPluginEndpointException>())!;
        await Assert.That(exception.Code).IsEqualTo("endpoint.operation_failed");
        var exception2 = (await Assert.That(() => Compile("demo", "/echo", "RouteFixtures:Missing")).ThrowsExactly<FurionPluginEndpointException>())!;
        await Assert.That(exception2.Code).IsEqualTo("endpoint.operation_failed");
        var exception3 = (await Assert.That(() => Compile("demo", "/echo", "RouteFixtures:")).ThrowsExactly<FurionPluginEndpointException>())!;
        await Assert.That(exception3.Code).IsEqualTo("endpoint.operation_failed");
        var exception4 = (await Assert.That(() => Compile("demo", "/echo", ":EchoString")).ThrowsExactly<FurionPluginEndpointException>())!;
        await Assert.That(exception4.Code).IsEqualTo("endpoint.operation_failed");
        var exception5 = (await Assert.That(() => Compile("demo", "/echo", "MissingType:Echo")).ThrowsExactly<FurionPluginEndpointException>())!;
        await Assert.That(exception5.Code).IsEqualTo("endpoint.operation_failed");
        var exception6 = (await Assert.That(() => Compile("demo", "/echo", "RouteInvalidFixtures:Generic")).ThrowsExactly<FurionPluginEndpointException>())!;
        await Assert.That(exception6.Code).IsEqualTo("endpoint.operation_failed");
        var exception7 = (await Assert.That(() => Compile("demo", "/echo", "RouteOverloadedFixtures:Overloaded")).ThrowsExactly<FurionPluginEndpointException>())!;
        await Assert.That(exception7.Code).IsEqualTo("endpoint.operation_failed");
        var exception8 = (await Assert.That(() => Compile("demo", "/echo", "DuplicateRouteType:Echo")).ThrowsExactly<FurionPluginEndpointException>())!;
        await Assert.That(exception8.Code).IsEqualTo("endpoint.operation_failed");
    }

    /// <summary>
    /// 验证编译端点携带方法与权限元数据
    /// </summary>
    [Test]
    public async Task Compile_ProducesEndpointWithMetadataAndFilter()
    {
        var endpoint = Compile("demo", "/echo/{id:int}", "RouteFixtures:EchoInt", "demo.read");

        var methods = endpoint.Metadata.GetMetadata<HttpMethodMetadata>()!;
        await Assert.That(methods.HttpMethods).IsEquivalentTo(["GET"], CollectionOrdering.Matching);
        var metadata = endpoint.Metadata.GetMetadata<FurionPluginEndpointMetadata>()!;
        await Assert.That(metadata.PluginId).IsEqualTo("demo");
        await Assert.That(metadata.Permission).IsEqualTo("demo.read");
        await Assert.That(metadata.Anonymous).IsFalse();
        await Assert.That(endpoint.RoutePattern.RawText!).Contains("echo");
        await Assert.That(endpoint.RoutePattern.RawText!).Contains("/furion/demo");
    }

    /// <summary>
    /// 验证权限短码按归属插件补全前缀
    /// </summary>
    [Test]
    public async Task Compile_ShortPermission_PrefixesPluginId()
    {
        var endpoint = Compile("demo", "/echo", "RouteFixtures:EchoString", "read");

        var metadata = endpoint.Metadata.GetMetadata<FurionPluginEndpointMetadata>()!;
        await Assert.That(metadata.Permission).IsEqualTo("demo.read");
    }

    /// <summary>
    /// 验证匿名声明写入匿名元数据
    /// </summary>
    [Test]
    public async Task Compile_AnonymousMetadata()
    {
        var endpoint = Compile("demo", "/open", "RouteFixtures:ReturnString", anonymous: true);

        await Assert.That(endpoint.Metadata.GetMetadata<FurionPluginEndpointMetadata>()!.Anonymous).IsTrue();
    }

    /// <summary>
    /// 验证管理槽声明式端点拼到管理前缀且不带插件标识
    /// </summary>
    [Test]
    public async Task Compile_AdminMount_PatternDropsPluginId()
    {
        var provider = new ServiceCollection().BuildServiceProvider();
        var endpoint = FurionDeclarativeEndpointFactory.Create("admin-console", new FurionPluginEndpoint { Method = "GET", Path = "plugins", Text = "ok" }, null, provider, mount: FurionPluginMountSlot.Admin);

        await Assert.That(endpoint.RoutePattern.RawText).IsEqualTo("/furion/plugins");
    }

    /// <summary>
    /// 验证根槽声明式端点直接挂宿主根
    /// </summary>
    [Test]
    public async Task Compile_RootMount_PatternAtHostRoot()
    {
        var provider = new ServiceCollection().BuildServiceProvider();
        var endpoint = FurionDeclarativeEndpointFactory.Create("root-app", new FurionPluginEndpoint { Method = "GET", Path = "api", Text = "ok" }, null, provider, mount: FurionPluginMountSlot.Root);

        await Assert.That(endpoint.RoutePattern.RawText).IsEqualTo("/api");
    }

    /// <summary>
    /// 验证插件槽声明式端点拼到带插件标识的公开前缀
    /// </summary>
    [Test]
    public async Task Compile_PluginMount_PatternKeepsPluginId()
    {
        var provider = new ServiceCollection().BuildServiceProvider();
        var endpoint = FurionDeclarativeEndpointFactory.Create("demo", new FurionPluginEndpoint { Method = "GET", Path = "data", Text = "ok" }, null, provider, mount: FurionPluginMountSlot.Plugin);

        await Assert.That(endpoint.RoutePattern.RawText).IsEqualTo("/furion/demo/data");
    }

    /// <summary>
    /// 验证声明式端点已手写挂载前缀时拒绝重复拼接
    /// </summary>
    [Test]
    public async Task Compile_PluginMount_AlreadyPrefixedPath_ThrowsRoutePrefixConflict()
    {
        var provider = new ServiceCollection().BuildServiceProvider();

        var exception = (await Assert.That(() =>
            FurionDeclarativeEndpointFactory.Create("demo", new FurionPluginEndpoint { Method = "GET", Path = "/furion/demo/data", Text = "ok" }, null, provider, mount: FurionPluginMountSlot.Plugin)).ThrowsExactly<FurionPluginRoutePrefixException>())!;

        await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginRoutePrefixConflictCode);
    }

    /// <summary>
    /// 验证文件端点按扩展名推断内容类型并返回文件内容
    /// </summary>
    /// <param name="fileName">资源文件名</param>
    /// <param name="content">文件内容</param>
    /// <param name="requestPath">端点路径</param>
    /// <param name="expectedContentType">期望的内容类型</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments("index.html", "<h1>hi</h1>", "/index", "text/html; charset=utf-8")]
    [Arguments("data.xyz", "raw", "/data", "application/octet-stream")]
    public async Task Compile_FileEndpoint_InfersContentType(string fileName, string content, string requestPath, string expectedContentType, CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        Directory.CreateDirectory(Path.Combine(directory, "assets"));
        await File.WriteAllTextAsync(Path.Combine(directory, "assets", fileName), content, cancellationToken);
        var provider = new ServiceCollection().BuildServiceProvider();
        try
        {
            var endpoint = FurionDeclarativeEndpointFactory.Create("demo", new FurionPluginEndpoint { Method = "GET", Path = requestPath, File = "assets/" + fileName }, null, provider, directory);
            var context = new DefaultHttpContext { RequestServices = provider, Response = { Body = new MemoryStream() } };

            await endpoint.RequestDelegate!(context);

            await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status200OK);
            await Assert.That(context.Response.ContentType).IsEqualTo(expectedContentType);
            context.Response.Body.Position = 0;
            await Assert.That(await new StreamReader(context.Response.Body).ReadToEndAsync(cancellationToken)).IsEqualTo(content);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证静态文件端点文件缺失时回写标准 404
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Compile_FileEndpoint_MissingFile_ReturnsUnifiedNotFound(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        var provider = new ServiceCollection().BuildServiceProvider();
        try
        {
            var endpoint = FurionDeclarativeEndpointFactory.Create("demo", new FurionPluginEndpoint { Method = "GET", Path = "/gone", File = "assets/missing.txt" }, null, provider, directory);
            var context = new DefaultHttpContext { RequestServices = provider, Response = { Body = new MemoryStream() } };

            await endpoint.RequestDelegate!(context);

            await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
            context.Response.Body.Position = 0;
            var body = await JsonSerializer.DeserializeAsync<ProblemDetails>(context.Response.Body, s_readOptions, cancellationToken);
            await Assert.That(body!.Status).IsEqualTo(StatusCodes.Status404NotFound);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证静态文件路径穿越在编译期拒绝
    /// </summary>
    [Test]
    public async Task Compile_FileEndpoint_Traversal_ThrowsEndpointException()
    {
        var directory = TestHelpers.CreateTempDirectory();
        var provider = new ServiceCollection().BuildServiceProvider();
        try
        {
            var exception = (await Assert.That(() => FurionDeclarativeEndpointFactory.Create("demo", new FurionPluginEndpoint { Method = "GET", Path = "/evil", File = "../evil.txt" }, null, provider, directory)).ThrowsExactly<FurionPluginEndpointException>())!;
            await Assert.That(exception.Code).IsEqualTo("endpoint.operation_failed");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证静态文件端点缺失安装目录在编译期拒绝
    /// </summary>
    [Test]
    public async Task Compile_FileEndpoint_MissingInstallPath_Throws()
    {
        var provider = new ServiceCollection().BuildServiceProvider();
        var declaration = new FurionPluginEndpoint { Method = "GET", Path = "/x", File = "a.txt" };

        var exception = (await Assert.That(() => FurionDeclarativeEndpointFactory.Create("demo", declaration, null, provider)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("installPath");
        var exception2 = (await Assert.That(() => FurionDeclarativeEndpointFactory.Create("demo", declaration, null, provider, " ")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("installPath");
    }

    /// <summary>
    /// 验证内联文本端点按声明内容类型回写
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Compile_TextEndpoint_ServesDeclaredContentType(CancellationToken cancellationToken)
    {
        var provider = new ServiceCollection().BuildServiceProvider();
        var endpoint = FurionDeclarativeEndpointFactory.Create("demo", new FurionPluginEndpoint { Method = "GET", Path = "/hello", Text = "<h1>hi</h1>", ContentType = "text/html" }, null, provider);
        var context = new DefaultHttpContext { RequestServices = provider, Response = { Body = new MemoryStream() } };

        await endpoint.RequestDelegate!(context);

        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status200OK);
        await Assert.That(context.Response.ContentType).IsEqualTo("text/html");
        context.Response.Body.Position = 0;
        await Assert.That(await new StreamReader(context.Response.Body).ReadToEndAsync(cancellationToken)).IsEqualTo("<h1>hi</h1>");
    }

    /// <summary>
    /// 验证内联文本端点缺省内容类型与空文本
    /// </summary>
    [Test]
    public async Task Compile_TextEndpoint_DefaultsToPlainTextAndAllowsEmpty()
    {
        var provider = new ServiceCollection().BuildServiceProvider();
        var plain = FurionDeclarativeEndpointFactory.Create("demo", new FurionPluginEndpoint { Method = "GET", Path = "/plain", Text = "hi" }, null, provider);
        var empty = FurionDeclarativeEndpointFactory.Create("demo", new FurionPluginEndpoint { Method = "GET", Path = "/empty", Text = "" }, null, provider);
        var context = new DefaultHttpContext { RequestServices = provider, Response = { Body = new MemoryStream() } };

        await plain.RequestDelegate!(context);
        await Assert.That(context.Response.ContentType).IsEqualTo("text/plain");

        context.Response.Body.SetLength(0);
        await empty.RequestDelegate!(context);
        await Assert.That(context.Response.ContentType).IsEqualTo("text/plain");
        context.Response.Body.Position = 0;
        await Assert.That(context.Response.Body.Length).IsEqualTo(0);
    }

    /// <summary>
    /// 验证声明完整性方案的端点携带签名元数据
    /// </summary>
    [Test]
    public async Task Compile_IntegrityDeclared_AddsIntegrityMetadata()
    {
        var declared = FurionDeclarativeEndpointFactory.Create("demo", new FurionPluginEndpoint { Method = "GET", Path = "/sealed", Handler = "RouteFixtures:ReturnString", Integrity = "hmac-sha256" }, typeof(RouteFixtures).Assembly, new ServiceCollection().BuildServiceProvider());
        var plain = Compile("demo", "/open", "RouteFixtures:ReturnString", anonymous: true);

        await Assert.That(declared.Metadata.GetMetadata<FurionRequestSignatureMetadata>()).IsNotNull();
        await Assert.That(plain.Metadata.GetMetadata<FurionRequestSignatureMetadata>()).IsNull();
    }

    /// <summary>
    /// 验证声明互调面的端点携带互调元数据
    /// </summary>
    [Test]
    public async Task Compile_InteropDeclared_AddsInteropMetadata()
    {
        var interopOnly = FurionDeclarativeEndpointFactory.Create("demo", new FurionPluginEndpoint { Method = "GET", Path = "/sealed", Handler = "RouteFixtures:ReturnString", InteropOnly = true }, typeof(RouteFixtures).Assembly, new ServiceCollection().BuildServiceProvider());
        var callers = FurionDeclarativeEndpointFactory.Create("demo", new FurionPluginEndpoint { Method = "GET", Path = "/listed", Handler = "RouteFixtures:ReturnString", InteropCallers = ["alpha"] }, typeof(RouteFixtures).Assembly, new ServiceCollection().BuildServiceProvider());
        var plain = Compile("demo", "/open", "RouteFixtures:ReturnString", anonymous: true);

        var interopMetadata = interopOnly.Metadata.GetMetadata<FurionPluginEndpointMetadata>()!;
        await Assert.That(interopMetadata.InteropOnly).IsTrue();
        await Assert.That(interopMetadata.RequiresPluginCaller).IsTrue();
        await Assert.That(interopMetadata.InteropCallers).IsNull();
        var callerMetadata = callers.Metadata.GetMetadata<FurionPluginEndpointMetadata>()!;
        await Assert.That(callerMetadata.InteropOnly).IsFalse();
        await Assert.That(callerMetadata.RequiresPluginCaller).IsTrue();
        await Assert.That(callerMetadata.InteropCallers).IsEquivalentTo(["alpha"], CollectionOrdering.Matching);
        await Assert.That(plain.Metadata.GetMetadata<FurionPluginEndpointMetadata>()!.RequiresPluginCaller).IsFalse();
    }

    /// <summary>
    /// 验证声明接受域的端点携带域元数据
    /// </summary>
    [Test]
    public async Task Compile_RealmsDeclared_AddsRealmMetadata()
    {
        var scoped = FurionDeclarativeEndpointFactory.Create("demo", new FurionPluginEndpoint { Method = "GET", Path = "/items", Handler = "RouteFixtures:ReturnString", Permission = "items.read", Realms = ["self", "partner"] }, typeof(RouteFixtures).Assembly, new ServiceCollection().BuildServiceProvider());
        var plain = Compile("demo", "/open", "RouteFixtures:ReturnString", anonymous: true);

        var realm = scoped.Metadata.GetMetadata<FurionRealmAttribute>();
        await Assert.That(realm).IsNotNull();
        await Assert.That(realm!.Realms).IsEquivalentTo(["self", "partner"], CollectionOrdering.Matching);
        await Assert.That(plain.Metadata.GetMetadata<FurionRealmAttribute>()).IsNull();
    }

    /// <summary>
    /// 验证查询串与路径约束原生绑定服务
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Declarative_QueryAndRouteBinding_Served(CancellationToken cancellationToken)
    {
        using var app = await BootAsync([("demo", "/echo", "RouteFixtures:EchoString", null, true), ("demo", "/id/{id:int}", "RouteFixtures:EchoInt", null, true)], cancellationToken: cancellationToken);
        using var client = new HttpClient();
        var url = app.Urls.First();

        var echo = await client.GetAsync(url + "/furion/demo/echo?value=hi", cancellationToken);
        await Assert.That((int)echo.StatusCode).IsEqualTo(StatusCodes.Status200OK);
        await Assert.That(echo.Content.Headers.ContentType?.MediaType).IsEqualTo("text/plain");
        var echoBody = await echo.Content.ReadAsStringAsync(cancellationToken);
        await Assert.That(echoBody).IsEqualTo("hi");

        var id = await client.GetAsync(url + "/furion/demo/id/42", cancellationToken);
        await Assert.That((int)id.StatusCode).IsEqualTo(StatusCodes.Status200OK);
        var idBody = await id.Content.ReadFromJsonAsync<int>(cancellationToken: cancellationToken);
        await Assert.That(idBody).IsEqualTo(42);

        var bad = await client.GetAsync(url + "/furion/demo/id/abc", cancellationToken);
        await Assert.That((int)bad.StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
    }

    /// <summary>
    /// 验证对象、空值与各类结果的响应包装
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Declarative_ResultWrapping_AllKinds(CancellationToken cancellationToken)
    {
        using var app = await BootAsync([("demo", "/obj", "RouteFixtures:ReturnObject", null, true), ("demo", "/null", "RouteFixtures:ReturnNull", null, true), ("demo", "/iresult", "RouteFixtures:ReturnIResult", null, true), ("demo", "/bytes", "RouteFixtures:ReturnBytes", null, true)], cancellationToken: cancellationToken);
        using var client = new HttpClient();
        var url = app.Urls.First();

        var objBody = await (await client.GetAsync(url + "/furion/demo/obj", cancellationToken)).Content.ReadFromJsonAsync<FurionRoutePayload>(cancellationToken: cancellationToken);
        await Assert.That(objBody!.Name).IsEqualTo("obj");

        var nullResponse = await client.GetAsync(url + "/furion/demo/null", cancellationToken);
        await Assert.That((int)nullResponse.StatusCode).IsEqualTo(StatusCodes.Status204NoContent);

        var iresult = await client.GetAsync(url + "/furion/demo/iresult", cancellationToken);
        var iresultBody = await iresult.Content.ReadFromJsonAsync<JsonElement>(cancellationToken: cancellationToken);
        await Assert.That(iresultBody.GetProperty("ok").GetBoolean()).IsTrue();

        var bytes = await (await client.GetAsync(url + "/furion/demo/bytes", cancellationToken)).Content.ReadAsByteArrayAsync(cancellationToken);
        await Assert.That(bytes).IsEquivalentTo(new byte[] { 4, 5, 6 }, CollectionOrdering.Matching);
    }

    /// <summary>
    /// 验证匿名端点放行、受保护端点要求登录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Declarative_Gate_DecisionMatrix(CancellationToken cancellationToken)
    {
        using var app = await BootAsync([("demo", "/open", "RouteFixtures:ReturnString", null, true), ("demo", "/protected", "RouteFixtures:ReturnString", "demo.read", false)], cancellationToken: cancellationToken);
        using var client = new HttpClient();
        var url = app.Urls.First();

        var open = await client.GetAsync(url + "/furion/demo/open", cancellationToken);
        await Assert.That((int)open.StatusCode).IsEqualTo(StatusCodes.Status200OK);

        var missing = await client.GetAsync(url + "/furion/demo/protected", cancellationToken);
        await Assert.That((int)missing.StatusCode).IsEqualTo(StatusCodes.Status401Unauthorized);
    }

    /// <summary>
    /// 验证认证挑战返回 401，匹配权限放行，权限不足返回 403
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Declarative_Gate_WithAuthenticationCapability(CancellationToken cancellationToken)
    {
        using var app = await BootAsync(
            [("demo", "/protected", "RouteFixtures:ReturnString", "demo.read", false), ("demo", "/forbidden", "RouteFixtures:ReturnString", "demo.deny", false)],
            auth: new FakeGate
            {
                Validator = token => token == "good" ? new ClaimsPrincipal(new ClaimsIdentity("test")) : null,
                PermissionChecker = (_, permission) => permission == "demo.read"
            },
            cancellationToken: cancellationToken);
        using var client = new HttpClient();
        var url = app.Urls.First();

        var noToken = await client.GetAsync(url + "/furion/demo/protected", cancellationToken);
        await Assert.That((int)noToken.StatusCode).IsEqualTo(StatusCodes.Status401Unauthorized);

        using var bad = new HttpRequestMessage(HttpMethod.Get, url + "/furion/demo/protected");
        bad.Headers.Authorization = new("Bearer", "bad");
        var invalid = await client.SendAsync(bad, cancellationToken);
        await Assert.That((int)invalid.StatusCode).IsEqualTo(StatusCodes.Status401Unauthorized);

        using var good = new HttpRequestMessage(HttpMethod.Get, url + "/furion/demo/protected");
        good.Headers.Authorization = new("Bearer", "good");
        var allowed = await client.SendAsync(good, cancellationToken);
        await Assert.That((int)allowed.StatusCode).IsEqualTo(StatusCodes.Status200OK);
        await Assert.That(allowed.Content.Headers.ContentType?.MediaType).IsEqualTo("text/plain");
        var allowedBody = await allowed.Content.ReadAsStringAsync(cancellationToken);
        await Assert.That(allowedBody).IsEqualTo("hello");

        using var authenticated = new HttpRequestMessage(HttpMethod.Get, url + "/furion/demo/forbidden");
        authenticated.Headers.Authorization = new("Bearer", "good");
        var granted = await client.SendAsync(authenticated, cancellationToken);
        await Assert.That((int)granted.StatusCode).IsEqualTo(StatusCodes.Status403Forbidden);
        await Assert.That(granted.Content.Headers.ContentType?.MediaType).IsEqualTo("application/problem+json");
        using var forbidden = JsonDocument.Parse(await granted.Content.ReadAsStringAsync(cancellationToken));
        await Assert.That(forbidden.RootElement.GetProperty("code").GetString()).IsEqualTo("authentication.forbidden");
        await Assert.That(forbidden.RootElement.GetProperty("pluginId").GetString()).IsEqualTo("demo");
    }

    /// <summary>
    /// 验证移除插件后端点即时消失
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Declarative_RemovePlugin_EndpointGone(CancellationToken cancellationToken)
    {
        using var app = await BootAsync([("demo", "/echo", "RouteFixtures:EchoString", null, true)], cancellationToken: cancellationToken);
        using var client = new HttpClient();
        var url = app.Urls.First();
        app.Services.GetRequiredService<FurionPluginEndpointDataSource>().RemovePlugin("demo");

        var response = await client.GetAsync(url + "/furion/demo/echo?value=hi", cancellationToken);

        await Assert.That((int)response.StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
    }

    /// <summary>
    /// 验证字符串结果按 <c>text/plain</c> 原文回写
    /// </summary>
    /// <remarks>
    /// 原生 Minimal API 对 <c>string</c> 结果返回 <c>text/plain</c> 原文，不包 JSON 引号。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StringHandler_WritesTextPlainWithoutQuotes(CancellationToken cancellationToken)
    {
        var endpoint = Compile("demo", "/plain", "RouteFixtures:EchoString");
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddLogging().BuildServiceProvider(),
            Response = { Body = new MemoryStream() }
        };
        context.Request.Method = "GET";
        context.Request.Path = "/furion/demo/plain";
        context.Request.QueryString = new QueryString("?value=hi");

        await endpoint.RequestDelegate!(context);

        await Assert.That(context.Response.ContentType).IsEqualTo("text/plain; charset=utf-8");
        context.Response.Body.Position = 0;
        using var reader = new StreamReader(context.Response.Body);
        await Assert.That(await reader.ReadToEndAsync(cancellationToken)).IsEqualTo("hi");
    }

    /// <summary>
    /// 编译单条端点
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="path">端点路径</param>
    /// <param name="handler">处理器声明</param>
    /// <param name="permission">权限标识，默认空</param>
    /// <param name="anonymous">是否匿名，默认假</param>
    /// <returns>路由端点</returns>
    private static RouteEndpoint Compile(string pluginId, string path, string handler, string? permission = null, bool anonymous = false) => FurionDeclarativeEndpointFactory.Create(pluginId, new FurionPluginEndpoint { Method = "GET", Path = path, Handler = handler, Permission = permission, Anonymous = anonymous }, typeof(RouteFixtures).Assembly, new ServiceCollection().BuildServiceProvider());

    /// <summary>
    /// 验证显式声明不匿名的端点要求登录
    /// </summary>
    /// <remarks>
    /// 未配置 <see cref="Microsoft.AspNetCore.Authorization.AuthorizationOptions.FallbackPolicy" /> 时仍拒绝显式声明不匿名的端点。
    /// 声明式端点未声明匿名一律挂 <c>Furion</c> 策略，未声明 <c>anonymous</c> 的清单在装包期被拒绝。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Declarative_AnonymousFalseEndpoint_WithoutFallbackPolicy_RequiresLogin(CancellationToken cancellationToken)
    {
        using var app = await BootAsync([("demo", "/plain-open", "RouteFixtures:EchoString", null, false)], cancellationToken: cancellationToken);
        using var client = new HttpClient();

        using var response = await client.GetAsync(app.Urls.First() + "/furion/demo/plain-open?value=hi", cancellationToken);

        await Assert.That((int)response.StatusCode).IsEqualTo(StatusCodes.Status401Unauthorized);
    }

    /// <summary>
    /// 装配并启动声明式端点测试宿主
    /// </summary>
    /// <param name="declarations">端点声明组，含插件标识、路径、处理器、权限、匿名标记</param>
    /// <param name="auth">认证能力，空表示不注册</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已启动的 Web 应用</returns>
    private static async Task<WebApplication> BootAsync((string PluginId, string Path, string Handler, string? Permission, bool Anonymous)[] declarations, IFurionAuthenticationGate? auth = null, CancellationToken cancellationToken = default)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = TestHelpers.CreateTempDirectory(), EnvironmentName = "Test" });
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.AddFurion();
        if (auth is not null)
        {
            builder.Services.AddSingleton(auth);
        }

        var app = builder.Build();
        app.UseFurion();
        var source = app.Services.GetRequiredService<FurionPluginEndpointDataSource>();
        foreach (var (pluginId, path, handler, permission, anonymous) in declarations)
        {
            source.Add(Compile(pluginId, path, handler, permission, anonymous));
        }

        if (auth is not null)
        {
            app.Services.GetRequiredService<FurionDynamicServiceRegistry>().Register("demo", ServiceDescriptor.Singleton(auth));
        }

        await app.StartBoundedAsync(cancellationToken: cancellationToken).WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
        return app;
    }

    /// <summary>
    /// 可替换校验逻辑的认证门替身
    /// </summary>
    /// <remarks>
    /// 认证门由认证插件实现，校验访问令牌与所需权限。
    /// 令牌校验与权限检查都由可注入委托提供。
    /// </remarks>
    private sealed class FakeGate : IFurionAuthenticationGate
    {
        /// <summary>
        /// 令牌校验器，返回空主体表示令牌非法
        /// </summary>
        public required Func<string, ClaimsPrincipal?> Validator { get; init; }

        /// <summary>
        /// 权限检查器
        /// </summary>
        public required Func<ClaimsPrincipal, string, bool> PermissionChecker { get; init; }

        /// <inheritdoc />
        public Task<ClaimsPrincipal?> ValidateTokenAsync(string token, CancellationToken cancellationToken = default) =>
            Task.FromResult(Validator(token));

        /// <inheritdoc />
        public Task<bool> CheckPermissionAsync(ClaimsPrincipal principal, string permission, CancellationToken cancellationToken = default) =>
            Task.FromResult(PermissionChecker(principal, permission));
    }
}
