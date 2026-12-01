// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http.Features;

namespace Furion.Tests;

/// <summary>
/// 插件认证方式的宿主控制面边界测试
/// </summary>
/// <remarks>
/// 认证方式由插件实现，在宿主请求上经看门狗回调执行，属插件代码。
/// 插件代码解析宿主控制面服务必须得到空，宿主自身解析与普通宿主服务不受影响。
/// </remarks>
public sealed class FurionAuthenticationBoundaryTests
{
    /// <summary>
    /// 验证插件代码解析宿主控制面服务为空而宿主照常
    /// </summary>
    [Test]
    public async Task PluginCode_CannotResolveHostControlSurfaceServices()
    {
        var server = new StubServer();
        var root = new ServiceCollection().AddSingleton<IServer>(server).BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        using var provider = new FurionRequestServiceProvider(root, registry);

        await Assert.That(provider.GetService(typeof(IServer))).IsSameReferenceAs(server).Because("host code must still resolve its own control-surface services");
        await Assert.That(provider.IsService(typeof(IServer))).IsTrue();

        object? resolvedInPlugin = server;
        var isServiceInPlugin = true;
        await FurionPluginCallbackContext.RunAsync(() =>
        {
            resolvedInPlugin = provider.GetService(typeof(IServer));
            isServiceInPlugin = provider.IsService(typeof(IServer));
            return Task.CompletedTask;
        });

        await Assert.That(resolvedInPlugin).IsNull().Because("plugin code must not resolve host control-surface services");
        await Assert.That(isServiceInPlugin).IsFalse().Because("capability probing must not advertise host control-surface services to plugin code");
    }

    /// <summary>
    /// 验证插件代码仍能解析普通宿主服务
    /// </summary>
    [Test]
    public async Task PluginCode_ResolvesOrdinaryHostServices()
    {
        var marker = new List<int> { 7 };
        var root = new ServiceCollection().AddSingleton<IReadOnlyList<int>>(marker).BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        using var provider = new FurionRequestServiceProvider(root, registry);

        object? resolvedInPlugin = null;
        await FurionPluginCallbackContext.RunAsync(() =>
        {
            resolvedInPlugin = provider.GetService(typeof(IReadOnlyList<int>));
            return Task.CompletedTask;
        });

        await Assert.That(resolvedInPlugin).IsSameReferenceAs(marker).Because("the boundary only denies host control-surface services");
    }

    /// <summary>
    /// 验证看门狗回调里的插件代码不能解析控制面服务
    /// </summary>
    /// <remarks>
    /// 认证方式与门禁都经看门狗回调执行。
    /// </remarks>
    [Test]
    public async Task WatchdogPluginCallback_CannotResolveHostControlSurfaceServices()
    {
        var server = new StubServer();
        using var services = new ServiceCollection()
            .AddSingleton<IServer>(server)
            .AddSingleton(new FurionOptions())
            .BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(services);
        using var requestProvider = new FurionRequestServiceProvider(services, registry);
        var accessor = new HttpContextAccessor
        {
            HttpContext = new DefaultHttpContext { RequestServices = requestProvider }
        };

        var call = FurionPluginBoundaryCall.Create(
            services,
            accessor.HttpContext,
            "probe-provider",
            NullLogger.Instance,
            FurionDefaults.WatchdogInvocationPhase);
        var (outcome, observed) = await FurionPluginWatchdog.GuardResultAsync(
            _ => Task.FromResult(accessor.HttpContext!.RequestServices.GetService(typeof(IServer))),
            call);

        await Assert.That(outcome.Succeeded).IsTrue();
        await Assert.That(observed).IsNull().Because("a plugin callback driven by the watchdog must not resolve IServer");
    }

    /// <summary>
    /// 宿主控制面服务替身
    /// </summary>
    private sealed class StubServer : IServer
    {
        /// <summary>
        /// 特性集合
        /// </summary>
        public IFeatureCollection Features { get; } = new FeatureCollection();

        /// <summary>
        /// 启动请求处理
        /// </summary>
        /// <typeparam name="TContext">请求上下文类型</typeparam>
        /// <param name="application">请求处理管道</param>
        /// <param name="cancellationToken">取消令牌</param>
        public Task StartAsync<TContext>(IHttpApplication<TContext> application, CancellationToken cancellationToken) where TContext : notnull
            => Task.CompletedTask;

        /// <summary>
        /// 停止服务
        /// </summary>
        /// <param name="cancellationToken">取消令牌</param>
        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        /// <summary>
        /// 释放资源
        /// </summary>
        public void Dispose()
        {
        }
    }
}
