// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 文件配置存储落盘刷盘与临时文件清理测试
/// </summary>
/// <remarks>
/// 覆盖落盘经过刷盘接缝，以及启动读取时清理同目录残留临时文件。
/// </remarks>
public sealed class FurionConfigStoreFsyncTests : IDisposable
{
    /// <summary>
    /// 临时根目录
    /// </summary>
    private readonly string _root = Path.Combine(Path.GetTempPath(), "furion-fsync-" + Guid.NewGuid().ToString("N"));

    /// <inheritdoc />
    public void Dispose() => TestHelpers.TryDeleteDirectory(_root);

    /// <summary>
    /// 验证落盘经过刷盘接缝
    /// </summary>
    [Test]
    public async Task Save_RoutesThroughFlushToDiskSeam()
    {
        var store = new CountingStore(new TestHostEnvironment(_root), new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                DataDirectory = "furion-data",
            },
        });

        store.Save([new FurionConfigurationStoredEntry("A:B", "v", false)], 1);

        await Assert.That(store.FlushCalls > 0).IsTrue();
    }

    /// <summary>
    /// 验证启动读取时清理残留临时文件
    /// </summary>
    [Test]
    public async Task Load_RemovesStaleTempFile()
    {
        var dataDirectory = Path.Combine(_root, "furion-data");
        Directory.CreateDirectory(dataDirectory);
        var temporary = Path.Combine(dataDirectory, "configuration.json.tmp");
        File.WriteAllText(temporary, "stale");

        var store = new CountingStore(new TestHostEnvironment(_root), new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                DataDirectory = "furion-data",
            },
        });
        store.Load();

        await Assert.That(File.Exists(temporary)).IsFalse();
    }

    /// <summary>
    /// 验证跨进程锁被占用时写路径不阻塞，降级为原子替换
    /// </summary>
    /// <remarks>
    /// 写在请求线程上执行，跨进程锁拿不到只能降级，不能睡等重试。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Save_WhenCrossProcessLockHeld_FallsBackToAtomicReplacement(CancellationToken cancellationToken)
    {
        var dataDirectory = Path.Combine(_root, "furion-data");
        Directory.CreateDirectory(dataDirectory);
        var store = new CountingStore(new TestHostEnvironment(_root), new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions { DataDirectory = "furion-data" },
        });
        var lockPath = Path.Combine(dataDirectory, "configuration.lock");
        using var held = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        var started = Stopwatch.GetTimestamp();
        store.Save([new FurionConfigurationStoredEntry("A:B", "v", false)], 1);
        var elapsed = Stopwatch.GetElapsedTime(started);

        await Assert.That(elapsed).IsLessThan(TimeSpan.FromMilliseconds(200));
        await Assert.That(File.Exists(Path.Combine(dataDirectory, "configuration.json"))).IsTrue();
        await Assert.That(store.Load()).Count().IsEqualTo(1);
    }

    /// <summary>
    /// 验证跨进程锁被占用时读取不被写请求拖住
    /// </summary>
    /// <remarks>
    /// 跨进程锁拿不到时写路径直接降级，进程内读不会被写请求拖住。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Save_WaitingForCrossProcessLock_DoesNotBlockInProcessReaders(CancellationToken cancellationToken)
    {
        var dataDirectory = Path.Combine(_root, "furion-data-lockfree");
        Directory.CreateDirectory(dataDirectory);
        var store = new CountingStore(new TestHostEnvironment(_root), new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions { DataDirectory = "furion-data-lockfree" },
        });
        var lockPath = Path.Combine(dataDirectory, "configuration.lock");
        using var held = new FileStream(lockPath, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);

        var save = Task.Run(() => store.Save([new FurionConfigurationStoredEntry("A:B", "v", false)], 1), cancellationToken);
        await store.WriteStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);

        var started = Stopwatch.GetTimestamp();
        store.Load();
        var elapsed = Stopwatch.GetElapsedTime(started);

        await Assert.That(elapsed < TimeSpan.FromMilliseconds(250)).IsTrue()
            .Because($"Waiting for the cross-process write lock must not hold the in-process configuration lock; Load took {elapsed}.");

        held.Dispose();
        await save.WaitAsync(TimeSpan.FromSeconds(5), cancellationToken);
    }

    /// <summary>
    /// 计数刷盘接缝调用次数的存储假实现
    /// </summary>
    /// <remarks>
    /// 重写刷盘接缝递增计数后再走基类真实落盘。
    /// </remarks>
    /// <param name="environment">宿主环境</param>
    /// <param name="options">大脑配置</param>
    private sealed class CountingStore(TestHostEnvironment environment, FurionOptions options)
        : FurionFileSystemConfigurationStore(environment, options)
    {
        /// <summary>
        /// 刷盘接缝调用次数
        /// </summary>
        public int FlushCalls;

        /// <summary>
        /// 首次进入写临时文件接缝时完成，供测试同步到真实写入点
        /// </summary>
        public TaskCompletionSource WriteStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        /// <inheritdoc />
        protected override void WriteTempFile(string temporary, string json)
        {
            Interlocked.Increment(ref FlushCalls);
            WriteStarted.TrySetResult();
            base.WriteTempFile(temporary, json);
        }
    }

    /// <summary>
    /// 测试宿主环境假实现
    /// </summary>
    /// <remarks>
    /// 内容根取构造参数，环境名固定为 Development，文件提供器用空实现。
    /// </remarks>
    /// <param name="contentRootPath">内容根目录</param>
    private sealed class TestHostEnvironment(string contentRootPath) : IHostEnvironment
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
}
