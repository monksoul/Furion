// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;
using Microsoft.AspNetCore.Routing;
using Microsoft.AspNetCore.Routing.Patterns;
using Microsoft.Extensions.Primitives;

namespace Furion.Tests;

/// <summary>
/// 插件根地址中间件的解析与响应测试
/// </summary>
/// <remarks>
/// 覆盖重定向、未解析回答 404、非根路径放行与静态入口回退。
/// </remarks>
public sealed class FurionPluginHomeMiddlewareTests
{
    /// <summary>
    /// 验证未声明根地址落点时放行给后续中间件
    /// </summary>
    [Test]
    public async Task Invoke_RootWithoutHome_PassesThrough()
    {
        var (context, passed) = await InvokeAsync(RootRecord(), "/furion/demo");

        await Assert.That(passed).IsTrue();
        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status200OK);
    }

    /// <summary>
    /// 验证目标命中插件端点时重定向到该路径
    /// </summary>
    [Test]
    public async Task Invoke_RootWithResolvedHome_Redirects()
    {
        var record = RootRecord(home: "/Monitor");
        var (context, passed) = await InvokeAsync(record, "/furion/demo", Endpoint("/furion/demo/Monitor"));

        await Assert.That(passed).IsFalse();
        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status302Found);
        await Assert.That(context.Response.Headers.Location.ToString()).IsEqualTo("/furion/demo/Monitor");
    }

    /// <summary>
    /// 验证端点模板带可选参数时同样命中目标
    /// </summary>
    /// <remarks>
    /// 可选参数缺省时同样命中。
    /// </remarks>
    [Test]
    public async Task Invoke_RootWithOptionalParameterTemplate_Redirects()
    {
        var record = RootRecord(home: "/Monitor");
        var (context, _) = await InvokeAsync(record, "/furion/demo", Endpoint("/furion/demo/Monitor/{id?}"));

        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status302Found);
    }

    /// <summary>
    /// 验证目标解析不出来时回答 404
    /// </summary>
    [Test]
    public async Task Invoke_RootWithUnresolvedHome_Answers404()
    {
        var record = RootRecord(home: "/Monitor");
        var (context, passed) = await InvokeAsync(record, "/furion/demo");

        await Assert.That(passed).IsFalse();
        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status404NotFound);
    }

    /// <summary>
    /// 验证进程型插件的目标由子进程提供，直接重定向
    /// </summary>
    [Test]
    public async Task Invoke_ProcessPluginHome_Redirects()
    {
        var record = RootRecord(home: "/dashboard", shape: FurionPluginShape.Process);
        var (context, passed) = await InvokeAsync(record, "/furion/demo/");

        await Assert.That(passed).IsFalse();
        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status302Found);
        await Assert.That(context.Response.Headers.Location.ToString()).IsEqualTo("/furion/demo/dashboard");
    }

    /// <summary>
    /// 验证插件内更深路径不归本中间件处理
    /// </summary>
    [Test]
    public async Task Invoke_DeepPath_PassesThrough()
    {
        var record = RootRecord(home: "/Monitor");
        var (_, passed) = await InvokeAsync(record, "/furion/demo/Monitor");

        await Assert.That(passed).IsTrue();
    }

    /// <summary>
    /// 验证插件未启用时放行
    /// </summary>
    [Test]
    public async Task Invoke_InactivePlugin_PassesThrough()
    {
        var record = RootRecord(home: "/Monitor");
        var (_, passed) = await InvokeAsync(record, "/furion/demo", active: false);

        await Assert.That(passed).IsTrue();
    }

    /// <summary>
    /// 验证静态入口不是默认文件名时根地址 301 到入口文件
    /// </summary>
    [Test]
    public async Task Invoke_FrontendEntryNotIndex_RedirectsPermanently()
    {
        var record = RootRecord(frontend: new FurionPluginFrontend { Path = "wwwroot", Entry = "main.html" });
        var (context, passed) = await InvokeAsync(record, "/furion/demo");

        await Assert.That(passed).IsFalse();
        await Assert.That(context.Response.StatusCode).IsEqualTo(StatusCodes.Status301MovedPermanently);
        await Assert.That(context.Response.Headers.Location.ToString()).IsEqualTo("/furion/demo/main.html");
    }

    /// <summary>
    /// 验证静态入口是默认文件名时放行
    /// </summary>
    [Test]
    public async Task Invoke_FrontendEntryIndex_PassesThrough()
    {
        var record = RootRecord(frontend: new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" });
        var (_, passed) = await InvokeAsync(record, "/furion/demo/");

        await Assert.That(passed).IsTrue();
    }

    /// <summary>
    /// 构造插件记录
    /// </summary>
    /// <param name="home">根地址落点，默认空</param>
    /// <param name="shape">插件形态，默认进程内</param>
    /// <param name="frontend">前端声明，默认空</param>
    /// <returns>插件记录</returns>
    private static FurionPluginRecord RootRecord(string? home = null, FurionPluginShape shape = FurionPluginShape.InProcess,
        FurionPluginFrontend? frontend = null) => new()
        {
            PluginId = "demo",
            Manifest = new FurionPluginManifest
            {
                Id = "demo",
                Name = "演示",
                Version = "1.0.0",
                Entry = "Demo.dll",
                Shape = shape,
                Home = home,
                Frontend = frontend
            },
            State = FurionPluginState.Enabled,
            InstallPath = Path.Combine(Path.GetTempPath(), "furion-home-tests", "demo"),
            InstalledAtUtc = DateTimeOffset.UnixEpoch
        };

    /// <summary>
    /// 构造插件端点
    /// </summary>
    /// <param name="pattern">路由模板</param>
    /// <returns>带插件归属的端点</returns>
    private static RouteEndpoint Endpoint(string pattern) => new(
        static _ => Task.CompletedTask,
        RoutePatternFactory.Parse(pattern),
        order: 0,
        new EndpointMetadataCollection(new FurionPluginEndpointMetadata("demo", PrefixBody: "furion/demo")),
        "test");

    /// <summary>
    /// 执行中间件
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <param name="path">请求路径</param>
    /// <param name="endpoint">随快照登记的端点，默认空</param>
    /// <param name="active">插件是否已启用，默认真</param>
    /// <returns>请求上下文与是否放行标记</returns>
    private static async Task<(HttpContext Context, bool Passed)> InvokeAsync(FurionPluginRecord record, string path,
        RouteEndpoint? endpoint = null, bool active = true)
    {
        var table = new FurionRootRouteTable();
        table.SetSources([new TestEndpointSource(endpoint is null ? [] : [endpoint])]);

        var passed = false;
        var middleware = new FurionPluginHomeMiddleware(
            static context =>
            {
                context.Response.StatusCode = StatusCodes.Status200OK;
                return Task.CompletedTask;
            },
            new TestPluginQuery(record, active),
            new FurionOptions { RoutePrefix = "/furion" },
            table,
            NullLogger<FurionPluginHomeMiddleware>.Instance);

        var context = new DefaultHttpContext();
        context.Response.Body = new MemoryStream();
        context.Request.Path = path;
        context.Request.Method = HttpMethods.Get;
        await middleware.InvokeAsync(context);
        passed = context.Response.StatusCode == StatusCodes.Status200OK && context.Response.Headers.Location.Count == 0;
        return (context, passed);
    }

    /// <summary>
    /// 测试用端点数据源
    /// </summary>
    /// <param name="endpoints">端点集合</param>
    private sealed class TestEndpointSource(IReadOnlyList<Endpoint> endpoints) : EndpointDataSource
    {
        /// <inheritdoc />
        public override IReadOnlyList<Endpoint> Endpoints { get; } = endpoints;

        /// <inheritdoc />
        public override IChangeToken GetChangeToken() => NullChangeToken.Singleton;
    }

    /// <summary>
    /// 测试用插件查询面
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <param name="active">插件是否已启用</param>
    private sealed class TestPluginQuery(FurionPluginRecord record, bool active) : IFurionPluginQuery
    {
        /// <inheritdoc />
        public IReadOnlyList<FurionPluginRecord> Installed { get; } = [record];

        /// <inheritdoc />
        public bool IsInstalled(string pluginId) => true;

        /// <inheritdoc />
        public bool IsActive(string pluginId) => active;

        /// <inheritdoc />
        public FurionPluginRecord? Find(string pluginId) => record;

        /// <inheritdoc />
        public string GetPublicPrefix(string pluginId) => "/furion/demo";

        /// <inheritdoc />
        public string GetFrontendPrefix(string pluginId) => "/furion/demo";

        /// <inheritdoc />
        public IReadOnlyList<string> FindDependents(string pluginId) => [];

        /// <inheritdoc />
        public IReadOnlyList<FurionPendingRestartInformation> PendingRestarts => [];

        /// <inheritdoc />
        public IReadOnlyList<string> PendingCleanup => [];

        /// <inheritdoc />
        public IReadOnlyList<FurionPluginCleanupDeadLetter> AbandonedCleanups => [];
    }
}
