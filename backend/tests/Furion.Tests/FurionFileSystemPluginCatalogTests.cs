// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Storage;

namespace Furion.Tests;

/// <summary>
/// 文件系统插件目录表的测试
/// </summary>
/// <remarks>
/// 覆盖 FurionFileSystemPluginCatalog 的扫描建索引、跳过非法包与按标识取包。
/// 目录不存在时不抛错，取包返回空。
/// 非法包在扫描期被跳过并记警告，不会静默消失。
/// </remarks>
public sealed class FurionFileSystemPluginCatalogTests
{
    /// <summary>
    /// 验证空目录被拒绝
    /// </summary>
    [Test]
    public async Task Constructor_BlankDirectory_Throws()
    {
        var exception = (await Assert.That(() => new FurionFileSystemPluginCatalog(" ")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("directory");
    }

    /// <summary>
    /// 验证不存在目录不抛错且无包
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Constructor_MissingDirectory_NoPackages(CancellationToken cancellationToken)
    {
        var directory = Path.Combine(TestHelpers.CreateTempDirectory(), "nope");
        var catalog = new FurionFileSystemPluginCatalog(directory);

        await Assert.That(await catalog.OpenPackageAsync("demo", cancellationToken)).IsNull();
    }

    /// <summary>
    /// 验证扫描合法包并按标识取包
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task OpenPackageAsync_IndexedPackages_ReturnsStream(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(directory, "a.fpkg"), TestHelpers.PackageWithManifest(TestHelpers.Manifest("aaa")).ToArray(), cancellationToken);
            await File.WriteAllBytesAsync(Path.Combine(directory, "b.fpkg"), TestHelpers.PackageWithManifest(TestHelpers.Manifest("bbb")).ToArray(), cancellationToken);
            var catalog = new FurionFileSystemPluginCatalog(directory);

            await using var stream = await catalog.OpenPackageAsync("aaa", cancellationToken);

            await Assert.That(stream).IsNotNull();
            await Assert.That(await catalog.OpenPackageAsync("ghost", cancellationToken)).IsNull();
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>
    /// 验证非法包在扫描期被跳过
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Constructor_InvalidPackages_Skipped(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(directory, "bad.fpkg"), "not a zip"u8.ToArray(), cancellationToken);
            await File.WriteAllBytesAsync(Path.Combine(directory, "no-manifest.fpkg"), TestHelpers.Package(("x.txt", "x")).ToArray(), cancellationToken);
            await File.WriteAllBytesAsync(Path.Combine(directory, "bad-manifest.fpkg"), TestHelpers.Package((FurionDefaults.ManifestFileName, "{ bad")).ToArray(), cancellationToken);
            var catalog = new FurionFileSystemPluginCatalog(directory);

            await Assert.That(await catalog.OpenPackageAsync("demo", cancellationToken)).IsNull();
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>
    /// 验证空插件标识被拒绝，查不到的标识返回空
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task OpenPackageAsync_BlankPluginId_Throws(CancellationToken cancellationToken)
    {
        var catalog = new FurionFileSystemPluginCatalog(TestHelpers.CreateTempDirectory());

        var exception = (await Assert.That(() => catalog.OpenPackageAsync(" ", cancellationToken)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("pluginId");
        await Assert.That(await catalog.OpenPackageAsync("demo", cancellationToken)).IsNull();
    }

    /// <summary>
    /// 验证非法包在扫描期被跳过时记录警告，不静默消失
    /// </summary>
    [Test]
    public async Task Constructor_InvalidPackages_LogsWarning()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            File.WriteAllBytes(Path.Combine(directory, "bad.fpkg"), "not a zip"u8.ToArray());
            var logger = new CapturingLogger();

            var catalog = new FurionFileSystemPluginCatalog(directory, logger: logger);

            await Assert.That(logger.Warnings).Contains(static message => message.Contains("bad.fpkg", StringComparison.Ordinal));
        }
        finally
        {
            Directory.Delete(directory, true);
        }
    }

    /// <summary>
    /// 只收集警告的内存日志记录器
    /// </summary>
    /// <remarks>
    /// 仅把警告级别的消息追加到公开的 Warnings 列表。
    /// 供断言检查目录扫描发现坏包时是否记了警告。
    /// </remarks>
    private sealed class CapturingLogger : ILogger<FurionFileSystemPluginCatalog>
    {
        /// <summary>
        /// 已记录的警告内容
        /// </summary>
        public List<string> Warnings { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                Warnings.Add(formatter(state, exception));
            }
        }
    }
}
