// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.PlatformModules;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Time.Testing;

namespace Furion.Tests;

/// <summary>
/// 运行时配置落盘测试
/// </summary>
/// <remarks>
/// 覆盖全量快照读写、机密值加密、缺少保护器与文件损坏时的降级。
/// </remarks>
public sealed class FurionConfigurationPersistenceTests : IDisposable
{
    /// <summary>
    /// 临时根目录
    /// </summary>
    private readonly string _root = Path.Combine(Path.GetTempPath(), "furion-config-" + Guid.NewGuid().ToString("N"));

    /// <inheritdoc />
    public void Dispose() => TestHelpers.TryDeleteDirectory(_root);

    /// <summary>
    /// 验证全量快照可原样读回
    /// </summary>
    [Test]
    public async Task Save_ThenLoad_RoundTrips()
    {
        var store = CreateStore(new TestProtectionProvider());
        store.Save([new FurionConfigurationStoredEntry("Furion:Plugins:demo:Port", "8080", false), new FurionConfigurationStoredEntry("Furion:Plugins:demo:Secret", "top-secret", true)], 1);

        var entries = store.Load();
        await Assert.That(entries).Count().IsEqualTo(2);
        await Assert.That(entries).Contains(entry => entry is { Key: "Furion:Plugins:demo:Port", Value: "8080", IsSecret: false });
        await Assert.That(entries).Contains(entry => entry is { Key: "Furion:Plugins:demo:Secret", Value: "top-secret", IsSecret: true });
    }

    /// <summary>
    /// 验证机密值不以明文落盘
    /// </summary>
    [Test]
    public async Task Save_SecretValue_IsEncryptedOnDisk()
    {
        var store = CreateStore(new TestProtectionProvider());
        store.Save([new FurionConfigurationStoredEntry("Furion:Plugins:demo:Secret", "top-secret", true)], 1);

        await Assert.That(File.ReadAllText(ConfigurationPath())).DoesNotContain("top-secret");
        await Assert.That((await Assert.That(store.Load()).HasSingleItem())!.Value).IsEqualTo("top-secret");
    }

    /// <summary>
    /// 验证没有数据保护时机密键不落盘
    /// </summary>
    [Test]
    public async Task Save_WithoutProtection_SkipsSecret()
    {
        var store = CreateStore();
        store.Save([new FurionConfigurationStoredEntry("Furion:Plugins:demo:Port", "8080", false), new FurionConfigurationStoredEntry("Furion:Plugins:demo:Secret", "top-secret", true)], 1);

        await Assert.That(File.ReadAllText(ConfigurationPath())).DoesNotContain("top-secret");
        var entry = (await Assert.That(store.Load()).HasSingleItem())!;
        await Assert.That(entry.Key).IsEqualTo("Furion:Plugins:demo:Port");
    }

    /// <summary>
    /// 验证损坏落盘文件被改名隔离且不再被静默覆盖
    /// </summary>
    [Test]
    public async Task Load_CorruptFile_QuarantinesFile()
    {
        var store = CreateStore();
        var path = ConfigurationPath();
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, "not-json");

        await Assert.That(store.Load()).IsEmpty();

        await Assert.That(File.Exists(path)).IsFalse();
        var quarantined = Directory.GetFiles(Path.GetDirectoryName(path)!, Path.GetFileName(path) + ".corrupt-*");
        await Assert.That(quarantined).HasSingleItem()
            .Because("a corrupt configuration file must be preserved under a quarantine name before the next save writes a new snapshot.");
        await Assert.That(File.ReadAllText(quarantined[0])).IsEqualTo("not-json");
    }

    /// <summary>
    /// 验证落盘损坏时按空副本降级
    /// </summary>
    [Test]
    public async Task Load_CorruptFile_ReturnsEmpty()
    {
        var store = CreateStore();
        Directory.CreateDirectory(Path.GetDirectoryName(ConfigurationPath())!);
        File.WriteAllText(ConfigurationPath(), "not-json");

        await Assert.That(store.Load()).IsEmpty();
    }

    /// <summary>
    /// 验证仅内存驱动不落盘
    /// </summary>
    [Test]
    public async Task InMemoryStore_DoesNotPersist()
    {
        IFurionConfigurationStore store = new FurionInMemoryConfigurationStore();
        store.Save([new FurionConfigurationStoredEntry("Furion:Plugins:demo:Port", "8080", false)], 1);

        await Assert.That(store.Load()).IsEmpty();
        await Assert.That(File.Exists(ConfigurationPath())).IsFalse();
    }

    /// <summary>
    /// 验证写入落盘并在下次启动时恢复
    /// </summary>
    [Test]
    public async Task Write_ThenRestart_RestoresValue()
    {
        var dataDirectory = Path.Combine(_root, "restart");
        using (var first = BuildHost(dataDirectory))
        {
            first.Configuration.GetFurionConfiguration()!.Set("Furion:Plugins:demo:Name", "persisted");
        }

        await Assert.That(File.Exists(Path.Combine(dataDirectory, "configuration.json"))).IsTrue();

        using var second = BuildHost(dataDirectory);

        await Assert.That(second.Configuration["Furion:Plugins:demo:Name"]).IsEqualTo("persisted");
    }

    /// <summary>
    /// 验证机密值在重启后仍能用固定密钥环解密
    /// </summary>
    [Test]
    public async Task Write_SecretThenRestart_KeepsDecryptableKeyRing()
    {
        var dataDirectory = Path.Combine(_root, "restart-secret");
        using (var first = BuildHost(dataDirectory))
        {
            first.Configuration.GetFurionConfiguration()!.Set("Furion:Plugins:demo:Secret", "top-secret", FurionDefaults.BrainId, isSecret: true);
        }

        await Assert.That(Directory.Exists(Path.Combine(dataDirectory, "dp-keys"))).IsTrue().Because("The configuration key ring must live under the data directory.");

        using var second = BuildHost(dataDirectory);
        await Assert.That(second.Configuration["Furion:Plugins:demo:Secret"]).IsEqualTo("top-secret");
    }

    /// <summary>
    /// 验证按键名判定为机密的键也加密落盘并能解密读回
    /// </summary>
    [Test]
    public async Task Write_HeuristicSecretKey_IsPersistedEncrypted()
    {
        var dataDirectory = Path.Combine(_root, "heuristic-secret");
        using (var first = BuildHost(dataDirectory))
        {
            first.Configuration.GetFurionConfiguration()!.Set("Furion:Plugins:demo:ApiKey", "visible-api-value");
        }

        await Assert.That(File.ReadAllText(Path.Combine(dataDirectory, "configuration.json"))).DoesNotContain("visible-api-value");

        using var second = BuildHost(dataDirectory);
        await Assert.That(second.Configuration["Furion:Plugins:demo:ApiKey"]).IsEqualTo("visible-api-value");
    }

    /// <summary>
    /// 验证把已有值补标记为机密时也会触发一次加密落盘
    /// </summary>
    [Test]
    public async Task Write_MarkExistingValueSecret_PersistsEncrypted()
    {
        var dataDirectory = Path.Combine(_root, "secret-mark");
        using (var first = BuildHost(dataDirectory))
        {
            var configuration = first.Configuration.GetFurionConfiguration()!;
            configuration.Set("Furion:Plugins:demo:Plain", "visible-plain-value");
            configuration.Set("Furion:Plugins:demo:Plain", "visible-plain-value", FurionDefaults.BrainId, isSecret: true);
        }

        await Assert.That(File.ReadAllText(Path.Combine(dataDirectory, "configuration.json"))).DoesNotContain("visible-plain-value");

        using var second = BuildHost(dataDirectory);
        await Assert.That(second.Configuration["Furion:Plugins:demo:Plain"]).IsEqualTo("visible-plain-value");
    }

    /// <summary>
    /// 验证整节替换时显式声明的自定义机密键加密落盘
    /// </summary>
    [Test]
    public async Task ReplaceSection_SecretKey_IsEncryptedOnDisk()
    {
        var dataDirectory = Path.Combine(_root, "replace-secret");
        using (var first = BuildHost(dataDirectory))
        {
            first.Configuration.GetFurionConfiguration()!.ReplaceSection(
                "Furion:Plugins:demo",
                new Dictionary<string, string?>(StringComparer.Ordinal) { ["DeploymentTicket"] = "visible-ticket-value" },
                FurionDefaults.BrainId,
                secretKeys: ["DeploymentTicket"]);
        }

        await Assert.That(File.ReadAllText(Path.Combine(dataDirectory, "configuration.json"))).DoesNotContain("visible-ticket-value");

        using var second = BuildHost(dataDirectory);
        await Assert.That(second.Configuration["Furion:Plugins:demo:DeploymentTicket"]).IsEqualTo("visible-ticket-value");
    }

    /// <summary>
    /// 验证仅内存形态不落盘
    /// </summary>
    [Test]
    public async Task PersistenceMemory_DoesNotWrite()
    {
        var dataDirectory = Path.Combine(_root, "memory");
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddFurionConfiguration(new FurionConfigurationOptions { Persistence = FurionConfigurationPersistence.Memory });
        builder.AddFurion(options => options.PluginHost.DataDirectory = dataDirectory);
        using var app = builder.Build();
        app.UseFurion();

        app.Configuration.GetFurionConfiguration()!.Set("Furion:Plugins:demo:Name", "volatile");

        await Assert.That(File.Exists(Path.Combine(dataDirectory, "configuration.json"))).IsFalse();
    }

    /// <summary>
    /// 建测试宿主
    /// </summary>
    /// <param name="dataDirectory">数据目录</param>
    /// <returns>已装配的宿主</returns>
    private static WebApplication BuildHost(string dataDirectory)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Configuration.AddFurionConfiguration();
        builder.AddFurion(options => options.PluginHost.DataDirectory = dataDirectory);
        var app = builder.Build();
        app.UseFurion();
        return app;
    }

    /// <summary>
    /// 建存储实例
    /// </summary>
    /// <param name="provider">数据保护提供程序</param>
    /// <returns>文件系统存储</returns>
    private FurionFileSystemConfigurationStore CreateStore(IDataProtectionProvider? provider = null) =>
        new(new TestEnvironment(_root), new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                DataDirectory = "furion-data"
            }
        }, provider);

    /// <summary>
    /// 验证跨进程锁被占用时写路径不睡眠重试
    /// </summary>
    /// <remarks>
    /// 锁竞争只能降级为原子替换，不能阻塞到重试耗尽。
    /// </remarks>
    [Test]
    public async Task Save_WhenLockHeld_DoesNotBlockOnRetry()
    {
        var store = CreateStore(new TestProtectionProvider());
        var directory = Path.Combine(_root, "furion-data");
        Directory.CreateDirectory(directory);
        await using var held = new FileStream(Path.Combine(directory, "configuration.lock"), FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
        var stopwatch = Stopwatch.StartNew();

        store.Save([new FurionConfigurationStoredEntry("Furion:Probe", "1", false)], 1);

        stopwatch.Stop();
        await Assert.That(stopwatch.ElapsedMilliseconds).IsLessThan(200L);
        await Assert.That(store.Load()).Count().IsEqualTo(1);
    }

    /// <summary>
    /// 验证陈旧临时文件按注入时钟与阈值清理
    /// </summary>
    /// <remarks>
    /// 只删超过陈旧阈值的临时文件，新的临时文件留给其他写入者。
    /// </remarks>
    [Test]
    public async Task ClearStaleTemporary_UsesInjectedClockAndThreshold()
    {
        var directory = Path.Combine(_root, "furion-data");
        Directory.CreateDirectory(directory);
        var now = DateTimeOffset.UtcNow;
        var stale = Path.Combine(directory, "configuration.json.stale.tmp");
        var fresh = Path.Combine(directory, "configuration.json.fresh.tmp");
        File.WriteAllText(stale, "x");
        File.WriteAllText(fresh, "x");
        File.SetLastWriteTimeUtc(stale, (now - TimeSpan.FromMinutes(30)).UtcDateTime);
        File.SetLastWriteTimeUtc(fresh, (now - TimeSpan.FromMinutes(1)).UtcDateTime);
        var store = new FurionFileSystemConfigurationStore(
            new TestEnvironment(_root),
            new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DataDirectory = "furion-data"
                }
            },
            timeProvider: new FakeTimeProvider(now),
            staleTemporaryAge: TimeSpan.FromMinutes(10));

        store.ClearStaleTemporary();

        await Assert.That(File.Exists(stale)).IsFalse();
        await Assert.That(File.Exists(fresh)).IsTrue();
    }

    /// <summary>
    /// 取落盘路径
    /// </summary>
    /// <returns>配置文件绝对路径</returns>
    private string ConfigurationPath() => Path.Combine(_root, "furion-data", "configuration.json");

    /// <summary>
    /// 配置持久化测试的宿主环境假实现
    /// </summary>
    /// <remarks>
    /// 内容根取构造参数，环境名固定为开发环境。
    /// 文件提供器用空实现。
    /// </remarks>
    /// <param name="contentRootPath">内容根目录</param>
    private sealed class TestEnvironment(string contentRootPath) : IHostEnvironment
    {
        /// <inheritdoc />
        public string EnvironmentName { get; set; } = Environments.Development;

        /// <inheritdoc />
        public string ApplicationName { get; set; } = "Furion.Tests";

        /// <inheritdoc />
        public string ContentRootPath { get; set; } = contentRootPath;

        /// <inheritdoc />
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }

    /// <summary>
    /// 返回可逆测试保护器的数据保护提供程序假实现
    /// </summary>
    /// <remarks>
    /// 无论用途参数取值，返回的保护器行为一致。
    /// 不做真实加密，只验证加解密往返。
    /// </remarks>
    private sealed class TestProtectionProvider : IDataProtectionProvider
    {
        /// <inheritdoc />
        public IDataProtector CreateProtector(string purpose) => new TestProtector();
    }

    /// <summary>
    /// 用异或加反转做可逆变换的测试保护器
    /// </summary>
    /// <remarks>
    /// 不是真实加密，只保证加解密往返。
    /// <c>Protect</c> 与 <c>Unprotect</c> 互为逆运算。
    /// </remarks>
    private sealed class TestProtector : IDataProtector
    {
        /// <inheritdoc />
        public IDataProtector CreateProtector(string purpose) => this;

        /// <inheritdoc />
        public byte[] Protect(byte[] plaintext) => [.. plaintext.Reverse().Select(static value => (byte)(value ^ 0x5A))];

        /// <inheritdoc />
        public byte[] Unprotect(byte[] protectedData) => [.. protectedData.Select(static value => (byte)(value ^ 0x5A)).Reverse()];
    }

    /// <summary>
    /// 验证持久化形态取值非法时拒绝
    /// </summary>
    [Test]

    public async Task Options_InvalidPersistence_Throws()
    {
        var options = new FurionConfigurationOptions { Persistence = (FurionConfigurationPersistence)99 };

        await Assert.That(() => options.Validate()).ThrowsExactly<ArgumentOutOfRangeException>();
    }

    /// <summary>
    /// 验证旧代次快照被拒绝落盘
    /// </summary>
    [Test]
    public async Task Save_StaleGeneration_IsRejected()
    {
        var store = CreateStore();
        store.Save([new FurionConfigurationStoredEntry("Furion:Probe", "new", false)], 5);
        store.Save([new FurionConfigurationStoredEntry("Furion:Probe", "old", false)], 3);

        var entry = (await Assert.That(store.Load()).HasSingleItem())!;
        await Assert.That(entry.Value).IsEqualTo("new");
    }

    /// <summary>
    /// 验证并发回写时终态等于最后提交值
    /// </summary>
    /// <remarks>
    /// 第一个写入方的落盘被挡住时，第二个写入方提交新值。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Persist_ConcurrentWrites_LastCommittedValueWins(CancellationToken cancellationToken)
    {
        var provider = new FurionConfigurationProvider();
        var store = new BlockingFirstSaveStore();
        var firstWriter = Task.Run(() =>
        {
            provider.Set("Furion:Concurrent:Value", "first", FurionDefaults.BrainId);
            FurionConfigurationModule.Persist(provider, store, NullLogger.Instance);
        }, cancellationToken);
        await Assert.That(store.FirstSaveEntered.Wait(TimeSpan.FromSeconds(10), cancellationToken)).IsTrue()
            .Because("the first persist must reach the store before the second write starts");

        var secondWriter = Task.Run(() =>
        {
            provider.Set("Furion:Concurrent:Value", "second", FurionDefaults.BrainId);
            FurionConfigurationModule.Persist(provider, store, NullLogger.Instance);
        }, cancellationToken);
        _ = store.SecondSaveCompleted.Wait(TimeSpan.FromMilliseconds(500), cancellationToken);
        store.ReleaseFirstSave.Set();
        await Task.WhenAll(firstWriter, secondWriter).WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        var persisted = store.LastSaved.Single(static entry => entry.Key == "Furion:Concurrent:Value");
        await Assert.That(persisted.Value).IsEqualTo("second");
        await Assert.That(provider.TryGet("Furion:Concurrent:Value", out var live)).IsTrue();
        await Assert.That(live).IsEqualTo("second");
    }

    /// <summary>
    /// 挡住第一次落盘并记录后续落盘的测试存储
    /// </summary>
    /// <remarks>
    /// 第一次落盘停住直到放行。
    /// 第二次落盘完成时置信号。
    /// </remarks>
    private sealed class BlockingFirstSaveStore : IFurionConfigurationStore
    {
        /// <summary>
        /// 状态同步锁
        /// </summary>
        private readonly Lock _stateSync = new();

        /// <summary>
        /// 落盘次数
        /// </summary>
        private int _saveCount;

        /// <summary>
        /// 最近一次落盘内容
        /// </summary>
        private IReadOnlyList<FurionConfigurationStoredEntry> _lastSaved = [];

        /// <summary>
        /// 第一次落盘已进入的信号
        /// </summary>
        public ManualResetEventSlim FirstSaveEntered { get; } = new(false);

        /// <summary>
        /// 放行第一次落盘的信号
        /// </summary>
        public ManualResetEventSlim ReleaseFirstSave { get; } = new(false);

        /// <summary>
        /// 第二次落盘已完成的信号
        /// </summary>
        public ManualResetEventSlim SecondSaveCompleted { get; } = new(false);

        /// <summary>
        /// 最近一次落盘内容
        /// </summary>
        public IReadOnlyList<FurionConfigurationStoredEntry> LastSaved
        {
            get
            {
                lock (_stateSync)
                {
                    return _lastSaved;
                }
            }
        }

        /// <inheritdoc />
        public IReadOnlyList<FurionConfigurationStoredEntry> Load() => [];

        /// <inheritdoc />
        /// <exception cref="TimeoutException">第一次落盘在期限内没有被放行时抛出</exception>
        public void Save(IReadOnlyList<FurionConfigurationStoredEntry> entries, long generation)
        {
            var saveCount = Interlocked.Increment(ref _saveCount);
            if (saveCount == 1)
            {
                FirstSaveEntered.Set();
                if (!ReleaseFirstSave.Wait(TimeSpan.FromSeconds(10)))
                {
                    throw new TimeoutException("The first configuration save was not released in time.");
                }
            }
            else
            {
                SecondSaveCompleted.Set();
            }

            lock (_stateSync)
            {
                _lastSaved = [.. entries];
            }
        }
    }
}
