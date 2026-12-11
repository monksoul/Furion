// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Identity;
using Furion.Plugins.Registry;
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
    /// 验证插件代码不能解析别的插件声明的管理面契约
    /// </summary>
    /// <remarks>
    /// 身份认证方式在宿主请求上执行，必须走插件作用域的管理面归属检查。
    /// </remarks>
    [Test]
    public async Task PluginCode_CannotResolveOtherPluginAdministrationContracts()
    {
        var boundary = new FurionPluginAdministrationBoundary();
        boundary.Register("furion-identity", [typeof(IFurionAuthAuditStore).FullName!]);
        var audit = new StubAuthAuditStore();
        var root = new ServiceCollection()
            .AddSingleton<IFurionAuthAuditStore>(audit)
            .BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        using var provider = new FurionRequestServiceProvider(
            root,
            registry,
            isProtectedAdministrationContract: boundary.IsProtectedFor);

        await Assert.That(provider.GetService(typeof(IFurionAuthAuditStore))).IsSameReferenceAs(audit).Because("host code must still resolve administration contracts");

        object? fromOtherPlugin = audit;
        object? fromOwnerPlugin = null;
        await FurionPluginCallbackContext.RunAsync(() =>
        {
            FurionAmbientPluginContext.Run("root-frontend", () => fromOtherPlugin = provider.GetService(typeof(IFurionAuthAuditStore)));
            FurionAmbientPluginContext.Run("furion-identity", () => fromOwnerPlugin = provider.GetService(typeof(IFurionAuthAuditStore)));
            return Task.CompletedTask;
        });

        await Assert.That(fromOtherPlugin).IsNull().Because("a plugin callback must not resolve another plugin's administration contract");
        await Assert.That(fromOwnerPlugin).IsSameReferenceAs(audit).Because("the declaring plugin keeps access to its own administration contract");
    }

    /// <summary>
    /// 验证第三方登录插件能解析只读外部身份查询契约，但解析不到写面存储契约
    /// </summary>
    [Test]
    public async Task PluginCode_CanResolveExternalLoginLookup_ButNotStore()
    {
        var boundary = new FurionPluginAdministrationBoundary();
        boundary.Register("furion-identity", [typeof(IFurionExternalLoginStore).FullName!]);
        var store = new StubExternalLoginStore();
        var lookup = (IFurionExternalLoginLookup)store;
        var root = new ServiceCollection()
            .AddSingleton<IFurionExternalLoginStore>(store)
            .AddSingleton<IFurionExternalLoginLookup>(lookup)
            .BuildServiceProvider();
        var registry = new FurionDynamicServiceRegistry(root);
        using var provider = new FurionRequestServiceProvider(
            root,
            registry,
            isProtectedAdministrationContract: boundary.IsProtectedFor);

        object? lookupFromPlugin = null;
        object? storeFromPlugin = store;
        await FurionPluginCallbackContext.RunAsync(() =>
        {
            FurionAmbientPluginContext.Run("github-auth", () => lookupFromPlugin = provider.GetService(typeof(IFurionExternalLoginLookup)));
            FurionAmbientPluginContext.Run("github-auth", () => storeFromPlugin = provider.GetService(typeof(IFurionExternalLoginStore)));
            return Task.CompletedTask;
        });

        await Assert.That(lookupFromPlugin).IsSameReferenceAs(lookup).Because("a login plugin must be able to read external login bindings");
        await Assert.That(storeFromPlugin).IsNull().Because("only the owning plugin may write external login bindings");
    }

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

    /// <summary>
    /// 外部身份绑定存储替身
    /// </summary>
    private sealed class StubExternalLoginStore : IFurionExternalLoginStore, IFurionExternalLoginLookup
    {
        /// <inheritdoc />
        public Task<int?> FindUserAsync(string providerId, string externalKey, string? tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult<int?>(null);

        /// <inheritdoc />
        public Task LinkAsync(int userId, string providerId, string externalKey, string? tenantId, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;

        /// <inheritdoc />
        public Task UnlinkAsync(int userId, string providerId, string? tenantId, CancellationToken cancellationToken = default) =>
            Task.CompletedTask;
    }

    /// <summary>
    /// 管理面审计存储替身
    /// </summary>
    private sealed class StubAuthAuditStore : IFurionAuthAuditStore
    {
        /// <inheritdoc />
        public Task RecordAsync(FurionAuthAuditEntry entry, CancellationToken cancellationToken = default) => Task.CompletedTask;

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionAuthAuditEntry>> GetRecentAsync(int take, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<FurionAuthAuditEntry>>([]);

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionAuthAuditEntry>> GetRecentAsync(int take, string? tenantId, CancellationToken cancellationToken = default) =>
            Task.FromResult<IReadOnlyList<FurionAuthAuditEntry>>([]);
    }
}
