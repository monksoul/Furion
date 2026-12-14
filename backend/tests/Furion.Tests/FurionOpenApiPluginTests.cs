// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Residue;
using Furion.Plugins.Runtime;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件内第三方文档库的端到端测试
/// </summary>
/// <remarks>
/// 文档与界面由插件自己提供。
/// 接口面默认只有本插件，声明后可换成整个应用。
/// </remarks>
public sealed class FurionOpenApiPluginTests
{
    /// <summary>
    /// 文档地址
    /// </summary>
    private const string DocumentPath = "/furion/openapi-plugin/swagger/v1/swagger.json";

    /// <summary>
    /// 验证默认只文档化本插件接口
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginHostedSwagger_DefaultsToOwnSurface(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await FurionOpenApiPluginTestHost.StartHostAsync(contentRoot);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await using (var views = await FurionViewsPluginTestHost.PackStagingAsync(cancellationToken: cancellationToken))
            {
                await Assert.That(await registry.TryInstallBundledAsync(views, cancellationToken)).IsTrue();
            }

            await InstallDocumentPluginAsync(registry, cancellationToken);

            using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };

            var pipeline = await GetWhenReadyAsync(client, "/furion/openapi-plugin/openapi-pipeline", cancellationToken);
            await Assert.That(pipeline).IsEqualTo("path=/openapi-pipeline;pathBase=");

            var surface = await GetWhenReadyAsync(client, "/furion/openapi-plugin/openapi-surface", cancellationToken);
            await Assert.That(surface).Contains("declared=True");
            var counts = surface.Split('|').Take(2).Select(int.Parse).ToList();
            await Assert.That(counts[0] > 0).IsTrue();
            await Assert.That(counts[1] > counts[0]).IsTrue();

            var json = await GetWhenReadyAsync(client, DocumentPath, cancellationToken);
            using var document = JsonDocument.Parse(json);
            var paths = document.RootElement.GetProperty("paths");

            await Assert.That(paths.TryGetProperty("/furion/openapi-plugin/openapi-pipeline", out _)).IsTrue();
            await Assert.That(paths.TryGetProperty("/furion/openapi-plugin/declared", out var declared)).IsTrue();
            await Assert.That(paths.TryGetProperty("/furion/openapi-plugin/declared-body/{id}", out var declaredBody)).IsTrue();
            await Assert.That(paths.TryGetProperty("/furion/openapi-plugin/OpenApiProbe/Ping/{id}", out _)).IsTrue();
            await Assert.That(paths.EnumerateObject()).Contains(static property => property.Name.StartsWith("/furion/openapi-plugin/OpenApiProbe/Ping", StringComparison.Ordinal));

            var ping = FindGetOperationByPath(paths, "OpenApiProbe/Ping");
            await Assert.That(ping.GetProperty("summary").GetString()).IsEqualTo("探针动作");

            var echoProbe = FindGetOperationByPath(paths, "OpenApiProbe/Echo");
            var echoParameter = echoProbe.GetProperty("parameters").EnumerateArray()
                .Single(static parameter => parameter.GetProperty("name").GetString() == "id");
            await Assert.That(echoParameter.GetProperty("description").GetString()).IsEqualTo("编号参数");

            var echo = declaredBody.GetProperty("post");
            await Assert.That(echo.GetProperty("description").GetString()).IsEqualTo("Echo declared payload");
            await Assert.That(echo.GetProperty("deprecated").GetBoolean()).IsTrue();
            await Assert.That(echo.GetProperty("tags").EnumerateArray().Select(static tag => tag.GetString())).Contains("declared");
            await Assert.That(echo.GetProperty("requestBody").GetProperty("content").EnumerateObject().Single().Name).IsEqualTo("application/json");
            await Assert.That(echo.GetProperty("parameters").EnumerateArray()).Contains(static parameter => parameter.GetProperty("in").GetString() == "path");

            await Assert.That(paths.TryGetProperty("/probe-host-endpoint", out _)).IsFalse();
            await Assert.That(paths.TryGetProperty("/furion/auth/me", out _)).IsFalse();
            await Assert.That(paths.EnumerateObject()).DoesNotContain(static property => property.Name.StartsWith("/furion/views-plugin/", StringComparison.Ordinal));
            await Assert.That(paths.EnumerateObject()).DoesNotContain(static property => property.Name.Contains("swagger", StringComparison.OrdinalIgnoreCase));

            await Assert.That(paths.GetProperty("/furion/openapi-plugin/openapi-probe-explicit").GetProperty("get").TryGetProperty("requestBody", out _)).IsFalse();

            var declaredGet = declared.GetProperty("get");
            await Assert.That(declaredGet.TryGetProperty("requestBody", out _)).IsFalse();
            await Assert.That(declaredGet.GetProperty("responses").TryGetProperty("200", out _)).IsTrue();
            await Assert.That(declared.GetProperty("get").GetProperty("responses").TryGetProperty("200", out _)).IsTrue();

            var ui = await GetWhenReadyAsync(client, "/furion/openapi-plugin/swagger/index.html", cancellationToken);
            await Assert.That(ui).Contains("swagger").WithComparison(StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 按路径片段查找 GET 操作
    /// </summary>
    /// <param name="paths">swagger 路径集合</param>
    /// <param name="pathFragment">路径片段</param>
    /// <returns>GET 操作</returns>
    private static JsonElement FindGetOperationByPath(JsonElement paths, string pathFragment)
    {
        foreach (var property in paths.EnumerateObject())
        {
            if (property.Name.Contains(pathFragment, StringComparison.Ordinal)
                && property.Value.TryGetProperty("get", out var operation))
            {
                return operation;
            }
        }

        throw new InvalidOperationException("GET operation not found for path fragment: " + pathFragment);
    }

    /// <summary>
    /// 验证声明应用面后文档化整个应用并随卸载移除路径
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginHostedSwagger_ApplicationSurface_DocumentsEveryPlugin(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await FurionOpenApiPluginTestHost.StartHostAsync(contentRoot, applicationSurface: true);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await using (var views = await FurionViewsPluginTestHost.PackStagingAsync(cancellationToken: cancellationToken, includeXmlDocs: true))
            {
                await Assert.That(await registry.TryInstallBundledAsync(views, cancellationToken)).IsTrue();
            }

            await InstallDocumentPluginAsync(registry, cancellationToken);

            using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
            var json = await GetWhenReadyAsync(client, DocumentPath, cancellationToken);
            using (var document = JsonDocument.Parse(json))
            {
                var paths = document.RootElement.GetProperty("paths");
                await Assert.That(paths.TryGetProperty("/probe-host-endpoint", out _)).IsTrue();
                await Assert.That(paths.TryGetProperty("/furion/auth/me", out _)).IsTrue();
                await Assert.That(paths.TryGetProperty("/furion/auth/{provider}/login", out _)).IsTrue();

                var login = paths.GetProperty("/furion/auth/{provider}/login").GetProperty("post");
                await Assert.That(login.GetProperty("requestBody").GetProperty("content").EnumerateObject().Single().Name).IsEqualTo("application/json");

                var security = document.RootElement.GetProperty("security");
                await Assert.That(security.EnumerateArray().Single().TryGetProperty("Bearer", out _)).IsTrue();
                var scheme = document.RootElement.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer");
                await Assert.That(scheme.GetProperty("description").GetString()).DoesNotContain("Type Bearer").WithComparison(StringComparison.OrdinalIgnoreCase);

                await Assert.That(login.GetProperty("parameters").EnumerateArray()).Contains(static parameter => parameter.GetProperty("name").GetString() == "provider" && parameter.GetProperty("in").GetString() == "path");

                var callback = paths.GetProperty("/furion/auth/{provider}/callback").GetProperty("get");
                await Assert.That(callback.GetProperty("parameters").EnumerateArray()).Contains(static parameter => parameter.GetProperty("name").GetString() == "state" && parameter.GetProperty("in").GetString() == "query");
                await Assert.That(callback.GetProperty("parameters").EnumerateArray()).Contains(static parameter => parameter.GetProperty("name").GetString() == "provider" && parameter.GetProperty("in").GetString() == "path");

                var challenge = paths.GetProperty("/furion/auth/{provider}/challenge").GetProperty("get");
                await Assert.That(challenge.GetProperty("parameters").EnumerateArray()).Contains(static parameter => parameter.GetProperty("name").GetString() == "provider" && parameter.GetProperty("in").GetString() == "path");
                await Assert.That(challenge.GetProperty("parameters").EnumerateArray()).Contains(static parameter => parameter.GetProperty("name").GetString() == "returnTo" && parameter.GetProperty("in").GetString() == "query");
                await Assert.That(paths.TryGetProperty("/furion/auth/{provider}/exchange", out _)).IsTrue();
                await Assert.That(paths.EnumerateObject()).Contains(static property => property.Name.StartsWith("/furion/views-plugin/", StringComparison.Ordinal));
                await Assert.That(paths.EnumerateObject()).Contains(static property => property.Name.StartsWith("/furion/openapi-plugin/OpenApiProbe/Ping", StringComparison.Ordinal));

                var about = FindGetOperationByPath(paths, "Page/About");
                await Assert.That(about.GetProperty("summary").GetString()).IsEqualTo("关于页");
            }

            var duplicates = app.Services.GetRequiredService<IApiDescriptionGroupCollectionProvider>().ApiDescriptionGroups.Items
                .SelectMany(static group => group.Items)
                .GroupBy(static description => description.HttpMethod + " /" + (description.RelativePath ?? string.Empty).TrimStart('/'))
                .Where(static group => group.Count() > 1)
                .Select(static group => group.Key + " x" + group.Count())
                .ToList();
            await Assert.That(duplicates).IsEmpty();

            await registry.UninstallAsync(FurionViewsPluginTestHost.PluginId, null, cancellationToken);
            var afterUninstall = await GetUntilAsync(client, DocumentPath, static text => !text.Contains("/furion/views-plugin", StringComparison.Ordinal), cancellationToken);
            await Assert.That(afterUninstall).DoesNotContain("关于页");
            using (var document = JsonDocument.Parse(afterUninstall))
            {
                var paths = document.RootElement.GetProperty("paths");
                await Assert.That(paths.EnumerateObject()).DoesNotContain(static property => property.Name.StartsWith("/furion/views-plugin/", StringComparison.Ordinal));
                await Assert.That(paths.EnumerateObject()).Contains(static property => property.Name.StartsWith("/furion/openapi-plugin/OpenApiProbe/Ping", StringComparison.Ordinal));
            }
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证文档生成后新增插件只补路径不补 XML 注释
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginHostedSwagger_PluginInstalledAfterDocumentPlugin_AddsPathButNotXmlComments(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await FurionOpenApiPluginTestHost.StartHostAsync(contentRoot, applicationSurface: true);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await InstallDocumentPluginAsync(registry, cancellationToken);

            using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
            _ = await GetWhenReadyAsync(client, DocumentPath, cancellationToken);

            await using (var views = await FurionViewsPluginTestHost.PackStagingAsync(cancellationToken: cancellationToken, includeXmlDocs: true))
            {
                await Assert.That(await registry.TryInstallBundledAsync(views, cancellationToken)).IsTrue();
            }

            var json = await GetUntilAsync(
                client,
                DocumentPath,
                static text => text.Contains("/furion/views-plugin/", StringComparison.Ordinal),
                cancellationToken);

            using var document = JsonDocument.Parse(json);
            var paths = document.RootElement.GetProperty("paths");
            await Assert.That(paths.EnumerateObject()).Contains(static property => property.Name.StartsWith("/furion/views-plugin/", StringComparison.Ordinal));
            await Assert.That(json).DoesNotContain("关于页");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证重载文档插件刷新已缓存 XML 注释
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginHostedSwagger_ReloadDocumentPlugin_RefreshesXmlComments(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await FurionOpenApiPluginTestHost.StartHostAsync(contentRoot, applicationSurface: true);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await InstallDocumentPluginAsync(registry, cancellationToken);

            using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
            _ = await GetWhenReadyAsync(client, DocumentPath, cancellationToken);

            await using (var views = await FurionViewsPluginTestHost.PackStagingAsync(cancellationToken: cancellationToken, includeXmlDocs: true))
            {
                await Assert.That(await registry.TryInstallBundledAsync(views, cancellationToken)).IsTrue();
            }

            var administration = app.Services.GetRequiredService<IFurionPluginAdministration>();
            _ = await administration.ReloadAsync(FurionOpenApiPluginTestHost.PluginId, null, cancellationToken);

            var json = await GetUntilAsync(client, DocumentPath, static text => text.Contains("关于页", StringComparison.Ordinal), cancellationToken);
            await Assert.That(json).Contains("关于页");
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证重载文档插件后旧装载上下文回收且不登记待重启
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginHostedSwagger_ReloadAfterDocumentRequest_ReleasesPreviousLoadContext(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await FurionOpenApiPluginTestHost.StartHostAsync(contentRoot, applicationSurface: true);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await InstallDocumentPluginAsync(registry, cancellationToken);

            using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
            _ = await GetWhenReadyAsync(client, DocumentPath, cancellationToken);

            var pluginHost = app.Services.GetRequiredService<IFurionPluginHost>();
            var previousContext = FurionViewsPluginTestHost.CaptureLoadContext(pluginHost, FurionOpenApiPluginTestHost.PluginId);
            var previousContextReference = ToTypedContext(previousContext);
            var apiDescriptionProbe = app.Services.GetServices<IFurionPluginResidueProbe>()
                .Single(static candidate => string.Equals(candidate.Source, FurionPluginResidueSources.ApiDescriptions, StringComparison.Ordinal));
            await Assert.That(apiDescriptionProbe.Inspect(FurionOpenApiPluginTestHost.PluginId, previousContextReference)).IsNotNull();

            var administration = app.Services.GetRequiredService<IFurionPluginAdministration>();
            _ = await administration.ReloadAsync(FurionOpenApiPluginTestHost.PluginId, null, cancellationToken);
            await Assert.That(apiDescriptionProbe.Inspect(FurionOpenApiPluginTestHost.PluginId, previousContextReference)).IsNull();

            var deadline = Environment.TickCount64 + (long)TimeSpan.FromSeconds(20).TotalMilliseconds;
            while (previousContext.IsAlive && Environment.TickCount64 < deadline)
            {
                TestHelpers.ForceFullCollection();
                await Task.Delay(100, cancellationToken);
            }

            await Assert.That(previousContext.IsAlive).IsFalse();
            await Assert.That(app.Services.GetRequiredService<IFurionPluginQuery>().PendingRestarts)
                .DoesNotContain(static restart => restart.PluginId == FurionOpenApiPluginTestHost.PluginId);
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证应用面文档把提供方登录路径具体化并给出请求体结构
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginHostedSwagger_ApplicationSurface_DocumentsProviderLoginWithDeclaredRequestType(CancellationToken cancellationToken)
    {
        var contentRoot = TestHelpers.CreateTempDirectory();
        using var app = await FurionOpenApiPluginTestHost.StartHostAsync(contentRoot, applicationSurface: true);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await using (var identity = await TestHelpers.PackStagingAsync("acme-minimal-identity", cancellationToken: cancellationToken))
            {
                await Assert.That(await registry.TryInstallBundledAsync(identity, cancellationToken)).IsTrue();
            }

            await InstallDocumentPluginAsync(registry, cancellationToken);

            using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
            var json = await GetUntilAsync(
                client,
                DocumentPath,
                static text => text.Contains("/furion/auth/acme-minimal-identity/login", StringComparison.Ordinal),
                cancellationToken);

            using var document = JsonDocument.Parse(json);
            var paths = document.RootElement.GetProperty("paths");
            var login = paths.GetProperty("/furion/auth/acme-minimal-identity/login").GetProperty("post");
            var schema = login.GetProperty("requestBody").GetProperty("content").GetProperty("application/json").GetProperty("schema");

            var resolved = schema;
            if (schema.TryGetProperty("$ref", out var reference))
            {
                var name = reference.GetString()!.Split('/')[^1];
                resolved = document.RootElement.GetProperty("components").GetProperty("schemas").GetProperty(name);
            }

            await Assert.That(resolved.TryGetProperty("properties", out var properties)
                && properties.TryGetProperty("username", out _)
                && properties.TryGetProperty("password", out _)).IsTrue();
            await Assert.That(paths.TryGetProperty("/furion/auth/{provider}/login", out _)).IsFalse();
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 验证接口描述开关两态的应用面文档路径集合相等
    /// </summary>
    /// <remarks>
    /// 路径集合必须含全部认证入口与宿主最小 API，声明式端点也在其中。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginHostedSwagger_EndpointsApiExplorerStates_ProduceIdenticalPaths(CancellationToken cancellationToken)
    {
        var baseline = await ReadApplicationPathsAsync(explicitEndpointsApiExplorer: false, cancellationToken);
        var explicitRegistration = await ReadApplicationPathsAsync(explicitEndpointsApiExplorer: true, cancellationToken);

        await Assert.That(explicitRegistration).IsEquivalentTo(baseline, CollectionOrdering.Matching);

        string[] required =
        [
            "/furion/auth/{provider}/login",
            "/furion/auth/{provider}/refresh",
            "/furion/auth/{provider}/logout",
            "/furion/auth/{provider}/challenge",
            "/furion/auth/{provider}/callback",
            "/furion/auth/{provider}/exchange",
            "/furion/auth/me",
            "/furion/auth/providers",
            "/probe-host-endpoint"
        ];
        foreach (var path in required)
        {
            await Assert.That(baseline).Contains(path);
        }

        await Assert.That(baseline).Contains(static path => path.StartsWith("/furion/openapi-plugin/declared", StringComparison.Ordinal));
    }

    /// <summary>
    /// 按接口描述开关启动宿主并读出文档路径集合
    /// </summary>
    /// <param name="explicitEndpointsApiExplorer">是否在宿主再显式登记一次原生端点接口描述</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>排序后的文档路径集合</returns>
    private static async Task<string[]> ReadApplicationPathsAsync(bool explicitEndpointsApiExplorer, CancellationToken cancellationToken)
    {
        using var app = await FurionOpenApiPluginTestHost.StartHostAsync(TestHelpers.CreateTempDirectory(), applicationSurface: true, explicitEndpointsApiExplorer);
        try
        {
            var registry = app.Services.GetRequiredService<IFurionPluginRegistry>();
            await InstallDocumentPluginAsync(registry, cancellationToken);

            using var client = new HttpClient { BaseAddress = new Uri(FurionViewsPluginTestHost.GetServerAddress(app)) };
            var json = await GetWhenReadyAsync(client, DocumentPath, cancellationToken);
            using var document = JsonDocument.Parse(json);
            return document.RootElement.GetProperty("paths").EnumerateObject()
                .Select(static property => property.Name)
                .OrderBy(static path => path, StringComparer.Ordinal)
                .ToArray();
        }
        finally
        {
            await app.StopBoundedAsync(cancellationToken: cancellationToken);
        }
    }

    /// <summary>
    /// 安装文档插件并断言已激活
    /// </summary>
    /// <param name="registry">插件注册中心</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task InstallDocumentPluginAsync(IFurionPluginRegistry registry, CancellationToken cancellationToken)
    {
        await using var document = await FurionViewsPluginTestHost.PackStagingAsync(FurionOpenApiPluginTestHost.PluginId, cancellationToken: cancellationToken, includeXmlDocs: true);
        await Assert.That(await registry.TryInstallBundledAsync(document, cancellationToken)).IsTrue();

        var record = registry.Find(FurionOpenApiPluginTestHost.PluginId);
        await Assert.That(record is { State: FurionPluginState.Enabled }).IsTrue();
    }

    /// <summary>
    /// 限时取回成功响应正文
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="path">请求路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>响应正文</returns>
    private static Task<string> GetWhenReadyAsync(HttpClient client, string path, CancellationToken cancellationToken)
        => GetUntilAsync(client, path, static _ => true, cancellationToken);

    /// <summary>
    /// 限时取回满足条件的响应正文
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="path">请求路径</param>
    /// <param name="accept">正文判定</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>响应正文</returns>
    private static async Task<string> GetUntilAsync(HttpClient client, string path, Func<string, bool> accept, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 100; attempt++)
        {
            using var response = await client.GetAsync(path, cancellationToken);
            if (response.IsSuccessStatusCode)
            {
                var body = await response.Content.ReadAsStringAsync(cancellationToken);
                if (accept(body))
                {
                    return body;
                }
            }

            await Task.Delay(100, cancellationToken);
        }

        using var last = await client.GetAsync(path, cancellationToken);
        var text = await last.Content.ReadAsStringAsync(cancellationToken);
        await Assert.That(last.StatusCode).IsSuccess().Because($"Request to {path} did not succeed. Last status {(int)last.StatusCode}.");
        return text;
    }

    /// <summary>
    /// 把弱引用转换为装载上下文的泛型弱引用
    /// </summary>
    /// <param name="reference">弱引用</param>
    /// <returns>泛型弱引用，目标已回收时为空</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference<AssemblyLoadContext>? ToTypedContext(WeakReference reference)
        => reference.Target is AssemblyLoadContext context ? new WeakReference<AssemblyLoadContext>(context) : null;
}
