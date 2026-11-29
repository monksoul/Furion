// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Modules.Activation;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Residue;
using Furion.Plugins.Runtime;
using Furion.Plugins.Runtime.ExternalProcess;
using Furion.Plugins.Storage;
using Furion.Web.Endpoints;
using Furion.Web.Pipeline;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace Furion.Tests;

/// <summary>
/// 测试里搭建插件宿主运行环境的对象
/// </summary>
/// <remarks>
/// 装配插件运行所需的各项服务并与真实大脑一致。
/// 插件记录存内存，安装目录落在临时目录。
/// 用完必须释放，否则自建临时目录会残留。
/// 释放时关闭容器并删除自建临时目录。
/// 传入临时目录时由调用方负责删除。
/// </remarks>
internal sealed class HostGraph : IDisposable
{
    /// <summary>
    /// 依赖注入根容器
    /// </summary>
    private readonly ServiceProvider _root;

    /// <summary>
    /// 临时目录
    /// </summary>
    private readonly string _tempDir;

    /// <summary>
    /// 是否负责删除临时目录
    /// </summary>
    private readonly bool _ownsTempDir;

    /// <summary>
    /// 初始化测试图
    /// </summary>
    /// <param name="root">依赖注入根容器</param>
    /// <param name="tempDir">临时目录</param>
    /// <param name="ownsTempDir">是否负责删除临时目录</param>
    private HostGraph(ServiceProvider root, string tempDir, bool ownsTempDir)
    {
        _root = root;
        _tempDir = tempDir;
        _ownsTempDir = ownsTempDir;
    }

    /// <summary>
    /// 依赖注入根容器
    /// </summary>
    public IServiceProvider Root => _root;

    /// <summary>
    /// 运行时宿主
    /// </summary>
    public FurionPluginRuntimeHost Host => _root.GetRequiredService<FurionPluginRuntimeHost>();

    /// <summary>
    /// 动态服务注册表
    /// </summary>
    public FurionDynamicServiceRegistry Dynamic => _root.GetRequiredService<FurionDynamicServiceRegistry>();

    /// <summary>
    /// 跨插件解析器
    /// </summary>
    public FurionCrossPluginResolver Cross => _root.GetRequiredService<FurionCrossPluginResolver>();

    /// <summary>
    /// 自动发现中枢
    /// </summary>
    public FurionDiscoveryHub Hub => _root.GetRequiredService<FurionDiscoveryHub>();

    /// <summary>
    /// 事件总线
    /// </summary>
    public FurionEventBus Bus => _root.GetRequiredService<FurionEventBus>();

    /// <summary>
    /// 插件注册中心
    /// </summary>
    public FurionPluginRegistry Registry => (FurionPluginRegistry)_root.GetRequiredService<IFurionPluginRegistry>();

    /// <summary>
    /// 请求跟踪器
    /// </summary>
    public FurionPluginRequestTracker Tracker => _root.GetRequiredService<FurionPluginRequestTracker>();

    /// <summary>
    /// 插件端点数据源
    /// </summary>
    public FurionPluginEndpointDataSource EndpointSource => _root.GetRequiredService<FurionPluginEndpointDataSource>();

    /// <summary>
    /// 应用部件管理器
    /// </summary>
    public ApplicationPartManager PartManager => _root.GetRequiredService<ApplicationPartManager>();

    /// <summary>
    /// 临时目录
    /// </summary>
    public string TempDir => _tempDir;

    /// <summary>
    /// 装配测试图
    /// </summary>
    /// <param name="options">大脑配置，空时用默认配置</param>
    /// <param name="withDiscoveryStore">是否装配发现观测存储，默认 false</param>
    /// <param name="configure">额外注册回调，在构建前调用</param>
    /// <param name="tempDir">临时目录，空时自动创建并负责删除</param>
    /// <returns>已装配的测试图</returns>
    public static async Task<HostGraph> Build(
        FurionOptions? options = null,
        bool withDiscoveryStore = false,
        Action<IServiceCollection>? configure = null,
        string? tempDir = null)
    {
        var ownsTempDir = tempDir is null;
        var dir = tempDir ?? TestHelpers.CreateTempDirectory();
        var environment = new FakeWebEnvironment(dir);
        var furionOptions = options ?? new FurionOptions();

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddOptions();
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        services.AddSingleton<IHostEnvironment>(environment);
        services.AddSingleton<IWebHostEnvironment>(environment);
        services.TryAddSingleton<IHostApplicationLifetime, NullApplicationLifetime>();
        services.AddSingleton(furionOptions);
        services.TryAddSingleton(TimeProvider.System);

        services.TryAddSingleton<FurionEventBus>();
        services.TryAddSingleton<IFurionEventBus>(static sp => sp.GetRequiredService<FurionEventBus>());
        services.AddOptions<FurionEventOptions>();
        services.TryAddSingleton(static sp =>
        {
            var value = sp.GetRequiredService<IOptions<FurionEventOptions>>().Value;
            value.Validate();
            return value;
        });

        services.TryAddSingleton<IFurionPackageSignature, FurionPackageSignatureProtocol>();
        services.TryAddEnumerable(ServiceDescriptor.Singleton<IFurionCacheAnchor, FurionJsonCacheAnchor>());

        services.TryAddSingleton<FurionCrossPluginResolver>();
        services.TryAddSingleton<FurionPluginRequestTracker>();
        services.TryAddSingleton<FurionPluginPipelineTable>();
        services.TryAddSingleton<IFurionPluginIdentityProvider, FurionPluginIdentityProvider>();
        services.TryAddSingleton(sp => new FurionPendingLedger(
            sp.GetRequiredService<FurionOptions>(),
            sp.GetRequiredService<IHostEnvironment>(),
            NullLogger<FurionPendingLedger>.Instance));
        services.TryAddSingleton<FurionPluginResidueDiagnoser>();
        services.TryAddSingleton<FurionPluginReclaimer>();
        services.TryAddSingleton<IFurionPluginStore, FurionInMemoryPluginStore>();
        services.TryAddSingleton<IFurionConfigurationStore, FurionInMemoryConfigurationStore>();
        services.TryAddSingleton<IFurionPluginStorage>(sp => new FurionFileSystemPluginStorage(
            sp.GetRequiredService<FurionOptions>(),
            sp.GetRequiredService<IHostEnvironment>()));
        services.TryAddSingleton<FurionPluginEndpointDataSource>();
        services.TryAddSingleton<ApplicationPartManager>();
        services.TryAddSingleton<FurionDynamicServiceRegistry>();
        services.TryAddSingleton<FurionPluginRuntimeHost>();
        services.TryAddSingleton<IFurionPluginHost>(static sp => sp.GetRequiredService<FurionPluginRuntimeHost>());
        services.TryAddSingleton<IFurionPluginRegistry>(static sp => new FurionPluginRegistry(
            new FurionPluginRegistryCore(
                sp.GetRequiredService<IFurionPluginStore>(),
                sp.GetRequiredService<IFurionPluginStorage>(),
                sp.GetRequiredService<IFurionPluginHost>(),
                sp.GetRequiredService<FurionEventBus>(),
                sp.GetRequiredService<IHostEnvironment>(),
                sp.GetRequiredService<FurionOptions>(),
                sp.GetRequiredService<FurionPendingLedger>(),
                sp.GetRequiredService<ILogger<FurionPluginRegistry>>(),
                sp.GetService<TimeProvider>(),
                sp.GetService<FurionPluginReclaimer>()),
            new FurionPluginRegistryIntegrations(
                sp.GetRequiredService<IFurionPackageSignature>(),
                sp.GetService<FurionExternalProcessHost>(),
                sp.GetService<IFurionPluginCatalog>(),
                sp.GetService<FurionPluginResidueDiagnoser>(),
                sp.GetService<IFurionPackageTrustStore>(),
                sp)));

        services.TryAddSingleton(sp => new FurionDiscoveryHub(
            sp.GetService<FurionEventBus>(),
            sp.GetService<IFurionDiscoveryStore>(),
            sp.GetService<ILogger<FurionDiscoveryHub>>(),
            sp.GetService<TimeProvider>(),
            sp.GetRequiredService<FurionOptions>()));

        if (withDiscoveryStore)
        {
            services.TryAddSingleton(static sp => new FurionDiscoveryStore(new FurionDiscoveryOptions()));
            services.TryAddSingleton<IFurionDiscoveryStore>(static sp => sp.GetRequiredService<FurionDiscoveryStore>());
        }

        configure?.Invoke(services);

        var root = services.BuildServiceProvider(new ServiceProviderOptions { ValidateScopes = true });

        var hub = root.GetRequiredService<FurionDiscoveryHub>();
        await hub.DeclareAsync(FurionPluginDeclarationBinder.CreateEventHandlerDeclaration(
            root,
            root.GetRequiredService<IFurionEventBus>(),
            NullLogger.Instance));

        return new HostGraph(root, dir, ownsTempDir);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _root.Dispose();
        if (_ownsTempDir)
        {
            try
            {
                Directory.Delete(_tempDir, recursive: true);
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }
    }

    /// <summary>
    /// 不触发任何停止信号的宿主生命周期假实现
    /// </summary>
    /// <remarks>
    /// 三个取消令牌恒为 None，StopApplication 是空操作。
    /// 测试里不希望宿主自动停机时用它顶替真实生命周期。
    /// </remarks>
    private sealed class NullApplicationLifetime : IHostApplicationLifetime
    {
        /// <inheritdoc />
        public CancellationToken ApplicationStarted => CancellationToken.None;

        /// <inheritdoc />
        public CancellationToken ApplicationStopping => CancellationToken.None;

        /// <inheritdoc />
        public CancellationToken ApplicationStopped => CancellationToken.None;

        /// <inheritdoc />
        public void StopApplication()
        {
        }
    }

    /// <summary>
    /// 测试用 Web 宿主环境假实现
    /// </summary>
    /// <remarks>
    /// 内容根取构造参数。
    /// 环境名固定为 Testing。
    /// 内容根与 Web 根的文件提供器都用空实现。
    /// </remarks>
    /// <param name="contentRootPath">内容根目录</param>
    private sealed class FakeWebEnvironment(string contentRootPath) : IWebHostEnvironment
    {
        /// <inheritdoc />
        public string ApplicationName { get; set; } = "tests";

        /// <inheritdoc />
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();

        /// <inheritdoc />
        public string ContentRootPath { get; set; } = contentRootPath;

        /// <inheritdoc />
        public string EnvironmentName { get; set; } = "Testing";

        /// <inheritdoc />
        public IFileProvider WebRootFileProvider { get; set; } = new NullFileProvider();

        /// <inheritdoc />
        public string WebRootPath { get; set; } = "wwwroot";
    }
}
