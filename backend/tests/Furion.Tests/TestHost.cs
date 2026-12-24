// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;
using Microsoft.AspNetCore.Mvc.ApplicationParts;

namespace Furion.Tests;

/// <summary>
/// 基于真实宿主的插件测试环境
/// </summary>
internal sealed class TestHost : IDisposable
{
    /// <summary>
    /// 真实宿主应用
    /// </summary>
    private readonly TestHelpers.FurionTestApp _app;

    /// <summary>
    /// 初始化测试宿主
    /// </summary>
    /// <param name="app">真实宿主应用</param>
    private TestHost(TestHelpers.FurionTestApp app)
    {
        _app = app;
    }

    /// <summary>
    /// 依赖注入根容器
    /// </summary>
    public IServiceProvider Root => _app.App.Services;

    /// <summary>
    /// 运行时宿主
    /// </summary>
    public FurionPluginRuntimeHost Host => _app.RuntimeHost;

    /// <summary>
    /// 动态服务注册表
    /// </summary>
    public FurionDynamicServiceRegistry Dynamic => _app.DynamicRegistry;

    /// <summary>
    /// 跨插件解析器
    /// </summary>
    public FurionCrossPluginResolver Cross => _app.CrossPluginResolver;

    /// <summary>
    /// 自动发现中枢
    /// </summary>
    public FurionDiscoveryHub Hub => Root.GetRequiredService<FurionDiscoveryHub>();

    /// <summary>
    /// 事件总线
    /// </summary>
    public FurionEventBus Bus => Root.GetRequiredService<FurionEventBus>();

    /// <summary>
    /// 插件注册中心
    /// </summary>
    public FurionPluginRegistry Registry => (FurionPluginRegistry)_app.Registry;

    /// <summary>
    /// 请求跟踪器
    /// </summary>
    public FurionPluginRequestTracker Tracker => Root.GetRequiredService<FurionPluginRequestTracker>();

    /// <summary>
    /// 插件端点数据源
    /// </summary>
    public FurionPluginEndpointDataSource EndpointSource => Root.GetRequiredService<FurionPluginEndpointDataSource>();

    /// <summary>
    /// 应用部件管理器
    /// </summary>
    public ApplicationPartManager PartManager => Root.GetRequiredService<ApplicationPartManager>();

    /// <summary>
    /// 临时目录
    /// </summary>
    public string TempDir => _app.ContentRoot;

    /// <summary>
    /// 使用真实宿主装配测试环境
    /// </summary>
    /// <param name="options">大脑配置，默认空，空时用默认配置</param>
    /// <param name="configure">额外服务注册回调，默认空</param>
    /// <param name="tempDir">内容根目录，默认空，空时自动创建并在释放时删除</param>
    /// <returns>测试宿主</returns>
    public static Task<TestHost> Build(
        FurionOptions? options = null,
        Action<IServiceCollection>? configure = null,
        string? tempDir = null)
    {
        var app = TestHelpers.CreateApp(
            contentRoot: tempDir,
            configure: target => ApplyOptions(options, target),
            configureServices: configure);
        return Task.FromResult(new TestHost(app));
    }

    /// <summary>
    /// 把调用方选项复制到真实宿主选项
    /// </summary>
    /// <param name="source">调用方选项，空时使用默认值</param>
    /// <param name="target">真实宿主选项</param>
    private static void ApplyOptions(FurionOptions? source, FurionOptions target)
    {
        if (source is null)
        {
            return;
        }

        var snapshot = source.Snapshot();
        target.RoutePrefix = snapshot.RoutePrefix;
        target.PluginHost = snapshot.PluginHost;
        target.CacheEviction = snapshot.CacheEviction;
        target.RequestSecurity = snapshot.RequestSecurity;
        target.PluginCall = snapshot.PluginCall;
        target.Observability = snapshot.Observability;
        target.Security = snapshot.Security;
        target.Controllers = snapshot.Controllers;
        target.Modules = snapshot.Modules;
        target.HostLifecycle = snapshot.HostLifecycle;
    }

    /// <inheritdoc />
    public void Dispose() => _app.Dispose();
}
