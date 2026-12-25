// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

extern alias FurionPack;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Storage;
using FurionPack::Furion.Pack;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 待重启升级应用器测试
/// </summary>
/// <remarks>
/// 记录缺失或不可读时保留升级副本，不静默丢弃。
/// 严格信任策略下未受信的升级副本不得替换旧版本。
/// 带放行标记的未签名副本按未签名应用。
/// </remarks>
public sealed class FurionPendingUpgradeApplierTests
{
    /// <summary>
    /// 测试插件标识
    /// </summary>
    private const string PluginId = "staged";

    /// <summary>
    /// 验证记录缺失时保留待重启副本与台账条目
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ApplyAsync_RecordMissing_KeepsStagedCopyAndEntry(CancellationToken cancellationToken)
    {
        var context = CreateContext();
        StageUpgrade(context, previousVersion: "1.0.0", stagedVersion: "2.0.0");
        var discardCount = 0;
        var applier = CreateApplier(context, _ => null, (_, _) => discardCount++);

        var retained = await applier.ApplyAsync(cancellationToken);

        await Assert.That(retained).Contains(PluginId);
        await Assert.That(context.Storage.PendingUpgradeExists(PluginId)).IsTrue();
        await Assert.That(context.Ledger.GetRestarts()).Contains(static entry => entry.PluginId == PluginId && entry.Reason == FurionDefaults.PendingRestartReasonUpgrade);
        await Assert.That(discardCount).IsEqualTo(0);
    }

    /// <summary>
    /// 验证严格信任策略拒绝未受信升级副本并保留旧版本
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ApplyForPluginAsync_StrictPolicy_UntrustedCopy_KeepsPreviousVersion(CancellationToken cancellationToken)
    {
        var context = CreateContext(FurionPackageTrustPolicy.Strict);
        var previous = StageUpgrade(context, previousVersion: "1.0.0", stagedVersion: "2.0.0");
        var discardCount = 0;
        var applier = CreateApplier(context, _ => previous, (_, _) => discardCount++);

        var applied = await applier.ApplyForPluginAsync(PluginId, cancellationToken);

        await Assert.That(applied).IsTrue();
        await Assert.That(context.Storage.PendingUpgradeExists(PluginId)).IsFalse();
        await Assert.That(context.Ledger.GetRestarts()).DoesNotContain(static entry => entry.PluginId == PluginId);
        await Assert.That(ReadInstalledVersion(context.Storage)).IsEqualTo("1.0.0");
        await Assert.That(discardCount).IsEqualTo(0);
    }

    /// <summary>
    /// 验证严格策略下带放行标记的未签名副本按未签名应用
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ApplyForPluginAsync_StrictPolicy_AllowedUnsigned_AppliesAndRecordsUnsigned(CancellationToken cancellationToken)
    {
        var context = CreateContext(FurionPackageTrustPolicy.Strict);
        var previous = StageUpgrade(context, previousVersion: "1.0.0", stagedVersion: "2.0.0");
        context.Ledger.RegisterRestart(PluginId, "2.0.0", FurionDefaults.PendingRestartReasonUpgrade, allowUnsigned: true);
        FurionPluginRecord? replaced = null;
        var applier = CreateApplier(context, _ => previous, (_, _) => { }, (_, record) => replaced = record);

        var applied = await applier.ApplyForPluginAsync(PluginId, cancellationToken);

        await Assert.That(applied).IsTrue();
        await Assert.That(ReadInstalledVersion(context.Storage)).IsEqualTo("2.0.0");
        await Assert.That(context.Storage.PendingUpgradeExists(PluginId)).IsFalse();
        await Assert.That(context.Ledger.GetRestarts()).DoesNotContain(static entry => entry.PluginId == PluginId);
        await Assert.That(context.Ledger.IsRestartAllowedUnsigned(PluginId, FurionDefaults.PendingRestartReasonUpgrade)).IsFalse();
        await Assert.That(replaced).IsNotNull();
        await Assert.That(replaced!.TrustStatus).IsEqualTo(FurionPackageTrustStatus.Unsigned);
    }

    /// <summary>
    /// 验证放行标记不放行不受信的已签名副本
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ApplyForPluginAsync_StrictPolicy_AllowedUnsignedFlagOnSignedCopy_KeepsPreviousVersion(CancellationToken cancellationToken)
    {
        var context = CreateContext(FurionPackageTrustPolicy.Strict);
        using var rsa = RSA.Create(2048);
        var previous = await StageSignedUpgradeAsync(context, rsa, previousVersion: "1.0.0", stagedVersion: "2.0.0", cancellationToken);
        context.Ledger.RegisterRestart(PluginId, "2.0.0", FurionDefaults.PendingRestartReasonUpgrade, allowUnsigned: true);
        var applier = CreateApplier(context, _ => previous, (_, _) => { });

        var applied = await applier.ApplyForPluginAsync(PluginId, cancellationToken);

        await Assert.That(applied).IsTrue();
        await Assert.That(ReadInstalledVersion(context.Storage)).IsEqualTo("1.0.0");
        await Assert.That(context.Storage.PendingUpgradeExists(PluginId)).IsFalse();
        await Assert.That(context.Ledger.GetRestarts()).DoesNotContain(static entry => entry.PluginId == PluginId);
    }

    /// <summary>
    /// 验证撤销受信作者后严格策略拒绝暂存升级
    /// </summary>
    /// <remarks>
    /// 暂存副本的受信判定只看当前受信状态，不看旧记录是否受信。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ApplyForPluginAsync_StrictPolicy_RevokedAuthor_KeepsPreviousVersion(CancellationToken cancellationToken)
    {
        var context = CreateContext(FurionPackageTrustPolicy.Strict);
        using var rsa = RSA.Create(2048);
        var previous = await StageSignedUpgradeAsync(context, rsa, previousVersion: "1.0.0", stagedVersion: "2.0.0", cancellationToken);
        previous = previous with { TrustStatus = FurionPackageTrustStatus.Trusted };
        var applier = CreateApplier(context, _ => previous, (_, _) => { });

        var applied = await applier.ApplyForPluginAsync(PluginId, cancellationToken);

        await Assert.That(applied).IsTrue();
        await Assert.That(context.Storage.PendingUpgradeExists(PluginId)).IsFalse();
        await Assert.That(context.Ledger.GetRestarts()).DoesNotContain(static entry => entry.PluginId == PluginId);
        await Assert.That(ReadInstalledVersion(context.Storage)).IsEqualTo("1.0.0");
    }

    /// <summary>
    /// 验证带签名的升级副本按安装目录验签后成功落地
    /// </summary>
    /// <remarks>
    /// 清单里的入口是相对安装目录的写法。
    /// 入口文件必须按安装目录解析，否则签名失败、升级副本被丢弃。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ApplyForPluginAsync_SignedUpgradeWithRelativeEntry_Applies(CancellationToken cancellationToken)
    {
        var context = CreateContext(FurionPackageTrustPolicy.Warn);
        using var rsa = RSA.Create(2048);
        var previous = await StageSignedUpgradeAsync(context, rsa, previousVersion: "1.0.0", stagedVersion: "2.0.0", cancellationToken);
        var applier = CreateApplier(context, _ => previous, (_, _) => { });

        var applied = await applier.ApplyForPluginAsync(PluginId, cancellationToken);

        await Assert.That(applied).IsTrue();
        await Assert.That(ReadInstalledVersion(context.Storage)).IsEqualTo("2.0.0");
        await Assert.That(context.Storage.PendingUpgradeExists(PluginId)).IsFalse();
        await Assert.That(context.Ledger.GetRestarts()).DoesNotContain(static entry => entry.PluginId == PluginId);
    }

    /// <summary>
    /// 写入旧版本并暂存一个带作者签名的新版本
    /// </summary>
    /// <param name="context">测试上下文</param>
    /// <param name="rsa">作者密钥</param>
    /// <param name="previousVersion">旧版本</param>
    /// <param name="stagedVersion">暂存版本</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>旧版本记录</returns>
    private static async Task<FurionPluginRecord> StageSignedUpgradeAsync(ApplierContext context, RSA rsa, string previousVersion, string stagedVersion, CancellationToken cancellationToken)
    {
        var installPath = context.Storage.GetInstallPath(PluginId);
        WriteManifest(installPath, previousVersion);

        var stagedPath = Path.Combine(context.Temp, context.Options.PluginHost.InstallDirectory, ".pending-upgrade", PluginId);
        Directory.CreateDirectory(stagedPath);
        var entryPath = Path.Combine(stagedPath, "entry.dll");
        await File.WriteAllBytesAsync(entryPath, Encoding.UTF8.GetBytes("signed-entry"), cancellationToken);

        var protocol = new FurionPackageSignatureProtocol();
        string entrySha256;
        await using (var stream = File.OpenRead(entryPath))
        {
            entrySha256 = await protocol.ComputeEntrySha256HexAsync(stream, cancellationToken);
        }

        var authorJson = $$"""{"id":"{{PluginId}}","name":"{{PluginId}}","version":"{{stagedVersion}}","entry":"entry.dll","targetFurionVersion":"6","targetFrameworks":["net11.0"],"packageSha256":"{{entrySha256}}"}""";
        var signature = new FurionPackageSigner().Sign(authorJson, entrySha256, rsa, "tester", DateTimeOffset.UnixEpoch);
        var packagedJson = JsonSerializer.Serialize(new
        {
            id = PluginId,
            name = PluginId,
            version = stagedVersion,
            entry = "entry.dll",
            targetFurionVersion = "6",
            targetFrameworks = new[] { "net11.0" },
            packageSha256 = entrySha256,
            signature
        });
        await File.WriteAllTextAsync(Path.Combine(stagedPath, FurionDefaults.ManifestFileName), packagedJson, cancellationToken);
        WriteStagedIntegrity(context, stagedPath);
        context.Ledger.RegisterRestart(PluginId, stagedVersion, FurionDefaults.PendingRestartReasonUpgrade);

        var canonical = protocol.CreateCanonicalManifestJson(packagedJson, signature.Version);
        await Assert.That(protocol.Verify(signature, canonical, entrySha256)).IsTrue().Because("The test fixture itself must verify successfully.");
        await Assert.That(context.Storage.PendingUpgradeExists(PluginId)).IsTrue().Because("The staging directory must sit where the store expects it.");

        return new FurionPluginRecord
        {
            PluginId = PluginId,
            Manifest = new FurionPluginManifest { Id = PluginId, Name = PluginId, Version = previousVersion, Entry = "entry.dll" },
            State = FurionPluginState.Enabled,
            InstallPath = installPath,
            InstalledAtUtc = DateTimeOffset.UtcNow
        };
    }

    /// <summary>
    /// 构造测试上下文
    /// </summary>
    /// <param name="policy">包信任策略，默认 <see cref="FurionPackageTrustPolicy.Warn" /></param>
    /// <returns>测试上下文</returns>
    private static ApplierContext CreateContext(FurionPackageTrustPolicy policy = FurionPackageTrustPolicy.Warn)
    {
        var temp = TestHelpers.CreateTempDirectory();
        var options = new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions { PackageTrustPolicy = policy }
        };
        var environment = new TestHelpers.FakeEnvironment(temp);
        return new ApplierContext(
            temp,
            options,
            environment,
            new FurionFileSystemPluginStorage(options, environment),
            new FurionPendingLedger(options, environment, NullLogger<FurionPendingLedger>.Instance));
    }

    /// <summary>
    /// 写入旧版本并暂存新版本
    /// </summary>
    /// <param name="context">测试上下文</param>
    /// <param name="previousVersion">旧版本</param>
    /// <param name="stagedVersion">暂存版本</param>
    /// <returns>旧版本记录</returns>
    private static FurionPluginRecord StageUpgrade(ApplierContext context, string previousVersion, string stagedVersion)
    {
        var installPath = context.Storage.GetInstallPath(PluginId);
        WriteManifest(installPath, previousVersion);
        var stagedPath = Path.Combine(context.Temp, context.Options.PluginHost.InstallDirectory, ".pending-upgrade", PluginId);
        WriteManifest(stagedPath, stagedVersion);
        WriteStagedIntegrity(context, stagedPath);
        context.Ledger.RegisterRestart(PluginId, stagedVersion, FurionDefaults.PendingRestartReasonUpgrade);
        return new FurionPluginRecord
        {
            PluginId = PluginId,
            Manifest = new FurionPluginManifest { Id = PluginId, Name = PluginId, Version = previousVersion, Entry = "entry.dll" },
            State = FurionPluginState.Enabled,
            InstallPath = installPath,
            InstalledAtUtc = DateTimeOffset.UtcNow
        };
    }

    /// <summary>
    /// 为暂存副本写入预期哈希表
    /// </summary>
    /// <param name="context">测试上下文</param>
    /// <param name="stagedPath">待重启升级目录</param>
    private static void WriteStagedIntegrity(ApplierContext context, string stagedPath)
    {
        FurionPackageIntegrity.WriteFromDirectoryAsync(stagedPath, PluginId, context.Options, context.Environment, CancellationToken.None).GetAwaiter().GetResult(); // furion-wait-discipline-ignore: 同步测试夹具需在非异步 API 内写完整性表，调用只做本地文件哈希 | 为何有界: 只哈希本地暂存目录，无外部等待
        var table = File.ReadAllBytes(FurionPackageIntegrity.GetFilePath(context.Options, context.Environment, PluginId));
        File.WriteAllBytes(FurionPackageIntegrity.GetStagedFilePath(context.Options, context.Environment, PluginId), table);
        File.Delete(FurionPackageIntegrity.GetFilePath(context.Options, context.Environment, PluginId));
    }

    /// <summary>
    /// 验证暂存副本被篡改时保留旧版本并丢弃副本
    /// </summary>
    /// <remarks>
    /// 暂存目录落地前必须对照登记时的预期哈希表复验。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ApplyForPluginAsync_TamperedStagedCopy_KeepsPreviousVersion(CancellationToken cancellationToken)
    {
        var context = CreateContext(FurionPackageTrustPolicy.Warn);
        var previous = StageUpgrade(context, previousVersion: "1.0.0", stagedVersion: "2.0.0");
        var stagedPath = context.Storage.GetPendingUpgradePath(PluginId);
        await File.WriteAllTextAsync(Path.Combine(stagedPath, "entry.dll"), "tampered-payload", cancellationToken);
        var applier = CreateApplier(context, _ => previous, (_, _) => { });

        var applied = await applier.ApplyForPluginAsync(PluginId, cancellationToken);

        await Assert.That(applied).IsTrue();
        await Assert.That(ReadInstalledVersion(context.Storage)).IsEqualTo("1.0.0")
            .Because("a staged copy that no longer matches its recorded hashes must not replace the previous version.");
        await Assert.That(context.Storage.PendingUpgradeExists(PluginId)).IsFalse();
        await Assert.That(File.Exists(FurionPackageIntegrity.GetStagedFilePath(context.Options, context.Environment, PluginId))).IsFalse();
        await Assert.That(context.Ledger.GetRestarts()).DoesNotContain(static entry => entry.PluginId == PluginId);
    }

    /// <summary>
    /// 构造待重启升级应用器
    /// </summary>
    /// <param name="context">测试上下文</param>
    /// <param name="find">按插件标识读取记录</param>
    /// <param name="discardBackup">丢弃备份回调</param>
    /// <param name="replace">替换内存记录回调，默认空</param>
    /// <returns>应用器</returns>
    private static FurionPluginPendingUpgradeApplier CreateApplier(ApplierContext context, Func<string, FurionPluginRecord?> find, Action<string, string> discardBackup, Action<string, FurionPluginRecord>? replace = null) =>
        new(
            context.Storage,
            context.Options,
            context.Environment,
            context.Ledger,
            NullLogger.Instance,
            find,
            (pluginId, record) => replace?.Invoke(pluginId, record),
            _ => Task.CompletedTask,
            discardBackup);

    /// <summary>
    /// 写入指定版本的清单与入口文件
    /// </summary>
    /// <param name="directory">目标目录</param>
    /// <param name="version">版本</param>
    private static void WriteManifest(string directory, string version)
    {
        Directory.CreateDirectory(directory);
        var manifest = new FurionPluginManifest { Id = PluginId, Name = PluginId, Version = version, Entry = "entry.dll" };
        File.WriteAllText(Path.Combine(directory, FurionDefaults.ManifestFileName), JsonSerializer.Serialize(manifest));
        File.WriteAllText(Path.Combine(directory, "entry.dll"), "staged");
    }

    /// <summary>
    /// 读取安装目录里的清单版本
    /// </summary>
    /// <param name="storage">插件文件存储</param>
    /// <returns>版本号</returns>
    private static string ReadInstalledVersion(FurionFileSystemPluginStorage storage) =>
        JsonSerializer.Deserialize<FurionPluginManifest>(File.ReadAllText(Path.Combine(storage.GetInstallPath(PluginId), FurionDefaults.ManifestFileName)))!.Version;

    /// <summary>
    /// 应用器测试上下文
    /// </summary>
    /// <param name="Temp">临时根目录</param>
    /// <param name="Options">大脑配置</param>
    /// <param name="Environment">宿主环境</param>
    /// <param name="Storage">插件文件存储</param>
    /// <param name="Ledger">待重启台账</param>
    private sealed record ApplierContext(string Temp, FurionOptions Options, TestHelpers.FakeEnvironment Environment, FurionFileSystemPluginStorage Storage, FurionPendingLedger Ledger);
}
