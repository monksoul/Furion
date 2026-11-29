// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

extern alias FurionPack;
using FurionPack::Furion.Pack;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// FurionBundledPluginInstaller 测试
/// </summary>
/// <remarks>
/// 验证首启幂等安装、依赖自动补齐、非法包跳过与参数校验。
/// </remarks>
public sealed class FurionBundledPluginInstallerTests
{
    /// <summary>
    /// 验证参数校验
    /// </summary>
    [Test]
    public async Task Constructor_InvalidArguments_Throws()
    {
        using var testContext = new RegistryTestContext();

        var exception = (await Assert.That(() => new FurionBundledPluginInstaller(" ", testContext.Registry, NullLogger<FurionBundledPluginInstaller>.Instance)).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("directory");
        var exception2 = (await Assert.That(() => new FurionBundledPluginInstaller("x", null!, NullLogger<FurionBundledPluginInstaller>.Instance)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("registry");
        var exception3 = (await Assert.That(() => new FurionBundledPluginInstaller("x", testContext.Registry, null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("logger");
    }

    /// <summary>
    /// 验证不存在目录为无操作
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_MissingDirectory_NoOp(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        var installer = new FurionBundledPluginInstaller(Path.Combine(TestHelpers.CreateTempDirectory(), "nope"), testContext.Registry, NullLogger<FurionBundledPluginInstaller>.Instance);

        await installer.StartAsync(cancellationToken);

        await Assert.That(testContext.Registry.Installed).IsEmpty();
    }

    /// <summary>
    /// 验证启动时安装全部包且依赖经目录自动补齐
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_BundledPackages_InstallsWithDependencies(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(directory, "a.fpkg"), TestHelpers.PackageWithManifest(TestHelpers.Manifest("aaa", ["bbb>=1.0.0"])).ToArray(), cancellationToken);
            await File.WriteAllBytesAsync(Path.Combine(directory, "b.fpkg"), TestHelpers.PackageWithManifest(TestHelpers.Manifest("bbb")).ToArray(), cancellationToken);
            using var testContext = new RegistryTestContext(withCatalog: true);
            testContext.Catalog.Add("bbb", () => TestHelpers.PackageWithManifest(TestHelpers.Manifest("bbb")));
            var installer = new FurionBundledPluginInstaller(directory, testContext.Registry, NullLogger<FurionBundledPluginInstaller>.Instance);

            await installer.StartAsync(cancellationToken);

            await Assert.That(testContext.Registry.IsInstalled("aaa")).IsTrue();
            await Assert.That(testContext.Registry.IsInstalled("bbb")).IsTrue();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证随宿主通道允许官方命名空间前缀
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_OfficialNamespacePrefix_Installs(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(directory, "official.fpkg"), TestHelpers.PackageWithManifest(TestHelpers.Manifest("furion-demo")).ToArray(), cancellationToken);
            using var testContext = new RegistryTestContext();

            var installer = new FurionBundledPluginInstaller(directory, testContext.Registry, NullLogger<FurionBundledPluginInstaller>.Instance);
            await installer.StartAsync(cancellationToken);

            await Assert.That(testContext.Registry.IsInstalled("furion-demo")).IsTrue();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证开发来源覆盖的分发包跳过安装
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_DeveloperCoveredPackage_Skipped(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        var devDirectory = TestHelpers.CreateTempDirectory();
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(directory, "dev-covered.fpkg"), TestHelpers.PackageWithManifest(TestHelpers.Manifest("dev-covered")).ToArray(), cancellationToken);
            File.WriteAllText(Path.Combine(devDirectory, "furion-plugin.json"), JsonSerializer.Serialize(TestHelpers.Manifest("dev-covered")));
            using var testContext = new RegistryTestContext(options: new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    DeveloperPaths = [devDirectory],
                },
            });
            var lifecycle = (IFurionPluginRegistryLifecycle)testContext.Registry;
            await lifecycle.ActivatePendingAsync(cancellationToken);
            var installer = new FurionBundledPluginInstaller(directory, testContext.Registry, NullLogger<FurionBundledPluginInstaller>.Instance);

            await installer.StartAsync(cancellationToken);

            await Assert.That(testContext.Registry.IsInstalled("dev-covered")).IsFalse();
            await Assert.That(testContext.Host.Activated).Contains("dev-covered");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
            TestHelpers.TryDeleteDirectory(devDirectory, wait: true);
        }
    }

    /// <summary>
    /// 签名协议替身
    /// </summary>
    private static readonly FurionPackageSigner s_signer = new();

    /// <summary>
    /// 验证严格策略空受信库、生产环境下随宿主分发的未签名包仍按通道信任安装
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_StrictProductionEmptyTrustStore_BundledUnsigned_InstallsOnChannelTrust(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(directory, "official.fpkg"), TestHelpers.PackageWithManifest(TestHelpers.Manifest("bundle-unsigned")).ToArray(), cancellationToken);
            using var testContext = new RegistryTestContext(new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    PackageTrustPolicy = FurionPackageTrustPolicy.Strict,
                },
            }, withTrustStore: true, environmentName: "Production");
            var installer = new FurionBundledPluginInstaller(directory, testContext.Registry, NullLogger<FurionBundledPluginInstaller>.Instance);

            await installer.StartAsync(cancellationToken);

            await Assert.That(testContext.Registry.IsInstalled("bundle-unsigned")).IsTrue();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 验证严格策略有受信指纹时随宿主分发的签名包正常安装
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_StrictWithTrustedAuthor_BundledSigned_Installs(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            using var rsa = RSA.Create(2048);
            var fingerprint = Convert.ToHexString(SHA256.HashData(rsa.ExportSubjectPublicKeyInfo()));
            await using var package = await SignedPackage(rsa, "demo");
            await File.WriteAllBytesAsync(Path.Combine(directory, "demo.fpkg"), package.ToArray(), cancellationToken);
            using var testContext = new RegistryTestContext(new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    PackageTrustPolicy = FurionPackageTrustPolicy.Strict,
                    TrustedAuthors = [fingerprint],
                },
            }, withTrustStore: true);
            var installer = new FurionBundledPluginInstaller(directory, testContext.Registry, NullLogger<FurionBundledPluginInstaller>.Instance);

            await installer.StartAsync(cancellationToken);

            await Assert.That(testContext.Registry.IsInstalled("demo")).IsTrue();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }

    /// <summary>
    /// 构造当前版本自签名插件包
    /// </summary>
    /// <param name="rsa">作者密钥</param>
    /// <param name="id">插件标识</param>
    /// <returns>包流</returns>
    private static async Task<MemoryStream> SignedPackage(RSA rsa, string id)
    {
        var packageSha256 = await TestHelpers.PackageDigestAsync((id + ".dll", "stub"));
        var authorJson = $$"""{"id":"{{id}}","name":"demo","version":"1.0.0","entry":"{{id}}.dll","targetFurionVersion":"6","nugetPackages":{"A":"1.0.0"},"targetFrameworks":["net11.0"],"packageSha256":"{{packageSha256}}"}""";
        var entrySha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("stub")));
        var signature = s_signer.Sign(authorJson, entrySha256, rsa, "tester", DateTimeOffset.UnixEpoch);
        var packagedJson = JsonSerializer.Serialize(new
        {
            id,
            name = "demo",
            version = "1.0.0",
            entry = id + ".dll",
            targetFurionVersion = "6",
            nugetPackages = new Dictionary<string, string> { ["A"] = "1.0.0" },
            targetFrameworks = new[] { "net11.0" },
            packageSha256,
            signature
        });
        return TestHelpers.Package(("furion-plugin.json", packagedJson), (id + ".dll", "stub"));
    }

    /// <summary>
    /// 把全部日志条目记进列表的测试记录器
    /// </summary>
    /// <remarks>
    /// 每条记级别与格式化后的消息。
    /// 用例结束后查 Entries 断言日志内容。
    /// </remarks>
    private sealed class ListLogger : ILogger<FurionBundledPluginInstaller>
    {
        /// <summary>
        /// 日志条目
        /// </summary>
        public List<string> Entries { get; } = [];

        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Entries.Add(logLevel + ":" + formatter(state, exception));
    }

    /// <summary>
    /// 验证已装包幂等跳过与非法包跳过
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StartAsync_AlreadyInstalledAndInvalid_Skipped(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            await File.WriteAllBytesAsync(Path.Combine(directory, "a.fpkg"), TestHelpers.PackageWithManifest(TestHelpers.Manifest("aaa")).ToArray(), cancellationToken);
            await File.WriteAllBytesAsync(Path.Combine(directory, "bad.fpkg"), "not a zip"u8.ToArray(), cancellationToken);
            using var testContext = new RegistryTestContext();
            await testContext.InstallAsync(TestHelpers.Manifest("aaa"), new FurionInstallOptions { ActivateAfterInstall = false });
            await Assert.That(testContext.Registry.IsInstalled("aaa")).IsTrue();
            var logger = new ListLogger();
            var installer = new FurionBundledPluginInstaller(directory, testContext.Registry, logger);

            await installer.StartAsync(cancellationToken);

            await Assert.That(testContext.Registry.Installed).HasSingleItem();
            await Assert.That(testContext.Registry.IsInstalled("aaa")).IsTrue();
            await Assert.That(logger.Entries).Contains(entry => entry.Contains("already installed", StringComparison.Ordinal));
            await Assert.That(logger.Entries).Contains(entry => entry.Contains("rejected", StringComparison.Ordinal));
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory, wait: true);
        }
    }
}
