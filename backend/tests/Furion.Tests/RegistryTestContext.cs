// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Plugins.Storage;
using Furion.Web.Frontend;

namespace Furion.Tests;

/// <summary>
/// 插件注册中心的测试夹具
/// </summary>
/// <remarks>
/// 夹具指测试共用的一次性装配与清理对象。
/// 一次性拼装注册中心所需的存储、记录库、事件总线与临时目录。
/// 缺省用进程内记录库与临时目录文件存储，结束时回收待清理、释放根容器并删除临时目录。
/// 传入运行时宿主时才用真实装载容器加载插件，否则用假宿主。
/// 临时目录由调用方提供时本夹具不负责删除。
/// 默认包信任策略为 Warn，信任相关用例显式覆盖。
/// </remarks>
internal sealed class RegistryTestContext : IDisposable
{
    /// <summary>
    /// 初始化测试上下文
    /// </summary>
    /// <param name="options">大脑配置</param>
    /// <param name="withCatalog">是否注册插件目录，默认 false</param>
    /// <param name="storage">插件文件存储，空时使用临时目录文件系统存储</param>
    /// <param name="host">插件装载宿主，空时使用假宿主</param>
    /// <param name="tempDirectory">共享临时目录，非空时不负责删除</param>
    /// <param name="store">插件记录存储，空时使用进程内存储</param>
    /// <param name="ledger">待重启与待清理记录，空时使用临时目录文件记录</param>
    /// <param name="environmentName">宿主环境名，默认 Development 并允许开发插件直载，传 Production 可验证生产门禁</param>
    /// <param name="withTrustStore">是否装配受信作者公钥指纹库，默认不装配</param>
    /// <param name="logger">注册中心日志记录器，空时不记录</param>
    public RegistryTestContext(FurionOptions? options = null, bool withCatalog = false, IFurionPluginStorage? storage = null, IFurionPluginHost? host = null, string? tempDirectory = null, IFurionPluginStore? store = null, FurionPendingLedger? ledger = null, string environmentName = "Development", bool withTrustStore = false, ILogger<FurionPluginRegistry>? logger = null)
    {
        Options = options ?? new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions { PackageTrustPolicy = FurionPackageTrustPolicy.Warn }
        };
        TempDirectory = tempDirectory ?? TestHelpers.CreateTempDirectory();
        _ownsTempDirectory = tempDirectory is null;
        var environment = new TestHelpers.FakeEnvironment(TempDirectory) { EnvironmentName = environmentName };
        TrustStore = withTrustStore ? new FurionPackageTrustStore(Options, environment, logger: NullLogger<FurionPackageTrustStore>.Instance) : null;
        var services = new ServiceCollection();
        services.AddHttpContextAccessor();
        services.AddSingleton<IHostEnvironment>(environment);
        services.AddSingleton<IConfiguration>(new ConfigurationBuilder().Build());
        Bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        services.AddSingleton<IFurionEventBus>(Bus);
        if (withCatalog)
        {
            services.AddSingleton<IFurionPluginCatalog>(Catalog);
        }

        Services = services.BuildServiceProvider();
        Storage = storage ?? new FurionFileSystemPluginStorage(Options, environment);
        RuntimeHost = host;
        Store = store ?? new FurionInMemoryPluginStore();
        Ledger = ledger ?? new FurionPendingLedger(Options, new TestHelpers.FakeEnvironment(TempDirectory), NullLogger<FurionPendingLedger>.Instance);
        Registry = new FurionPluginRegistry(
            new FurionPluginRegistryCore(
                Store,
                Storage,
                host ?? Host,
                Bus,
                environment,
                Options,
                Ledger,
                logger ?? NullLogger<FurionPluginRegistry>.Instance,
                TimeProvider: null,
                Reclaimer: null),
            new FurionPluginRegistryIntegrations(
                new FurionPackageSignatureProtocol(),
                ExternalProcessHost: null,
                Catalog: withCatalog ? Catalog : null,
                ResidueDiagnoser: null,
                TrustStore,
                Services));
        Admin = new FurionAdminMountFileProvider(Registry, Bus);
    }

    /// <summary>
    /// 临时目录
    /// </summary>
    public string TempDirectory { get; }

    /// <summary>
    /// 是否负责删除临时目录
    /// </summary>
    private readonly bool _ownsTempDirectory;

    /// <summary>
    /// 大脑配置
    /// </summary>
    public FurionOptions Options { get; }

    /// <summary>
    /// 假插件宿主
    /// </summary>
    public TestHelpers.FakePluginHost Host { get; } = new();

    /// <summary>
    /// 注入的运行时宿主
    /// </summary>
    /// <remarks>
    /// 非空时注册中心使用真实运行时装载插件。
    /// </remarks>
    public IFurionPluginHost? RuntimeHost { get; }

    /// <summary>
    /// 假插件目录
    /// </summary>
    public TestHelpers.FakeCatalog Catalog { get; } = new();

    /// <summary>
    /// 事件总线
    /// </summary>
    public FurionEventBus Bus { get; }

    /// <summary>
    /// 插件记录存储
    /// </summary>
    public IFurionPluginStore Store { get; }

    /// <summary>
    /// 待重启与待清理记录
    /// </summary>
    public FurionPendingLedger Ledger { get; }

    /// <summary>
    /// 插件文件存储
    /// </summary>
    public IFurionPluginStorage Storage { get; }

    /// <summary>
    /// 服务提供器
    /// </summary>
    public IServiceProvider Services { get; }

    /// <summary>
    /// 插件注册中心
    /// </summary>
    public FurionPluginRegistry Registry { get; }

    /// <summary>
    /// 管理控制台文件提供器
    /// </summary>
    public FurionAdminMountFileProvider Admin { get; }

    /// <summary>
    /// 受信作者公钥指纹库，未要求装配时为空
    /// </summary>
    public IFurionPackageTrustStore? TrustStore { get; }

    /// <summary>
    /// 安装插件
    /// </summary>
    /// <remarks>
    /// 未传选项时，root 与 admin 挂载清单按通道信任安装。
    /// 本夹具只验证挂载语义，信任否定用例直接调用注册中心。
    /// </remarks>
    /// <param name="manifest">插件清单</param>
    /// <param name="options">安装选项</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>安装链</returns>
    public Task<IReadOnlyList<FurionPluginRecord>> InstallAsync(FurionPluginManifest manifest, FurionInstallOptions? options = null, CancellationToken cancellationToken = default) => Registry.InstallAsync(TestHelpers.PackageWithManifest(manifest), options ?? new FurionInstallOptions
    {
        ActivateAfterInstall = true,
        ChannelTrusted = manifest.MountAt is FurionPluginMountSlot.Root or FurionPluginMountSlot.Admin
    }, cancellationToken);

    /// <inheritdoc />
    public void Dispose()
    {
        Registry.DrainReclamationsAsync(null, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(30)).GetAwaiter().GetResult();
        (Services as IDisposable)?.Dispose();
        if (_ownsTempDirectory)
        {
            TestHelpers.TryDeleteDirectory(TempDirectory);
        }
    }
}
