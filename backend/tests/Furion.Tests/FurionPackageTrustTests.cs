// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

extern alias FurionPack;
using FurionPack::Furion.Pack;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Registry.Events;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件包签名信任链的测试
/// </summary>
/// <remarks>
/// 覆盖严格与告警策略下的未签名、不受信与受信判定。
/// 还覆盖批准流、配置受信、重新装载后仍受信与签名无效直接拒绝。
/// </remarks>
public sealed class FurionPackageTrustTests
{
    /// <summary>
    /// 共享的签名器实例
    /// </summary>
    private static readonly FurionPackageSigner s_signer = new();

    /// <summary>
    /// 验证受信库文件损坏时留档并加载为空
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TrustStore_CorruptFile_StartsEmptyAndQuarantines(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var environment = new TestHelpers.FakeEnvironment(directory);
            var trustDirectory = Path.Combine(directory, "furion-data", "trust");
            Directory.CreateDirectory(trustDirectory);
            await File.WriteAllTextAsync(Path.Combine(trustDirectory, "authorized-keys.json"), "{ not json", cancellationToken);

            var store = new FurionPackageTrustStore(new FurionOptions(), environment, logger: NullLogger<FurionPackageTrustStore>.Instance);

            await Assert.That(store.Entries).IsEmpty();
            await Assert.That(Directory.GetFiles(trustDirectory, "authorized-keys.json.invalid-*")).IsNotEmpty();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证严格策略下安装未签名包被拒
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_StrictUnsigned_Rejected(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Strict
            }
        }, withTrustStore: true);
        var manifest = Manifest("demo");

        var exception = (await Assert.That(async () => await
            context.Registry.InstallAsync(TestHelpers.PackageWithManifest(manifest), new FurionInstallOptions(), cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.trust_unsigned");
    }

    /// <summary>
    /// 验证严格策略下安装不受信签名包被拒且带回指纹
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_StrictUntrustedSigned_Rejected(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Strict
            }
        }, withTrustStore: true);
        using var rsa = RSA.Create(2048);
        var (package, fingerprint) = await SignedPackage(rsa, "demo");

        var exception = (await Assert.That(async () => await
            context.Registry.InstallAsync(package, new FurionInstallOptions(), cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.trust_untrusted");
        var denial = (await Assert.That(exception.Details).IsTypeOf<FurionPackageTrustDenial>())!;
        await Assert.That(denial.PluginId).IsEqualTo("demo");
        await Assert.That(denial.Fingerprint).IsEqualTo(fingerprint);
    }

    /// <summary>
    /// 验证批准指纹后严格策略下安装并标记受信
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_AfterApprove_Trusted(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Strict
            }
        }, withTrustStore: true);
        using var rsa = RSA.Create(2048);
        var (package, fingerprint) = await SignedPackage(rsa, "demo");

        await context.TrustStore!.AddAsync(fingerprint, "tester", approvedBy: "tester", cancellationToken);

        var chain = await context.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
        var record = (await Assert.That(chain).HasSingleItem())!;

        await Assert.That(record.Signed).IsTrue();
        await Assert.That(record.TrustStatus).IsEqualTo(FurionPackageTrustStatus.Trusted);
    }

    /// <summary>
    /// 验证告警策略下未签名包放行并标记未签名
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_WarnUnsigned_Allowed(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Warn
            }
        }, withTrustStore: true);

        var chain = await context.Registry.InstallAsync(TestHelpers.PackageWithManifest(Manifest("demo")), new FurionInstallOptions(), cancellationToken);
        var record = (await Assert.That(chain).HasSingleItem())!;

        await Assert.That(record.Signed).IsFalse();
        await Assert.That(record.TrustStatus).IsEqualTo(FurionPackageTrustStatus.Unsigned);
    }

    /// <summary>
    /// 验证告警策略下不受信签名包放行并标记不受信
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_WarnUntrustedSigned_Allowed(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Warn
            }
        }, withTrustStore: true);
        using var rsa = RSA.Create(2048);
        var (package, _) = await SignedPackage(rsa, "demo");

        var chain = await context.Registry.InstallAsync(package, new FurionInstallOptions(), cancellationToken);
        var record = (await Assert.That(chain).HasSingleItem())!;

        await Assert.That(record.Signed).IsTrue();
        await Assert.That(record.TrustStatus).IsEqualTo(FurionPackageTrustStatus.Untrusted);
    }

    /// <summary>
    /// 验证配置静态受信指纹启动即受信
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_ConfigTrustedAuthor_Allowed(CancellationToken cancellationToken)
    {
        using var rsa = RSA.Create(2048);
        var fingerprint = FingerprintOf(rsa);
        using var context = new RegistryTestContext(
            new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    PackageTrustPolicy = FurionPackageTrustPolicy.Strict,
                    TrustedAuthors = [fingerprint]
                }
            },
            withTrustStore: true);
        var (package, _) = await SignedPackage(rsa, "demo");

        await Assert.That(context.TrustStore!.Contains(fingerprint)).IsTrue();
        var chain = await context.Registry.InstallAsync(package, new FurionInstallOptions(), cancellationToken);

        await Assert.That((await Assert.That(chain).HasSingleItem())!.TrustStatus).IsEqualTo(FurionPackageTrustStatus.Trusted);
    }

    /// <summary>
    /// 验证 Strict 生产态签名包安装、禁用与卸载后无残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StrictProduction_SignedInstallDisableUninstall_LeavesNoResidue(CancellationToken cancellationToken)
    {
        using var rsa = RSA.Create(2048);
        var fingerprint = FingerprintOf(rsa);
        using var context = new RegistryTestContext(
            new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    PackageTrustPolicy = FurionPackageTrustPolicy.Strict,
                    TrustedAuthors = [fingerprint]
                }
            },
            withTrustStore: true,
            environmentName: "Production");
        var (package, _) = await SignedPackage(rsa, "demo");

        var chain = await context.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
        var record = (await Assert.That(chain).HasSingleItem())!;
        await Assert.That(record.Signed).IsTrue();
        await Assert.That(record.TrustStatus).IsEqualTo(FurionPackageTrustStatus.Trusted);
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
        var installPath = record.InstallPath;

        await context.Registry.DisableAsync("demo", null, cancellationToken);
        await Assert.That(context.Registry.Find("demo")!.State).IsEqualTo(FurionPluginState.Disabled);

        await context.Registry.UninstallAsync("demo", null, cancellationToken);
        await context.Registry.DrainReclamationsAsync("demo", cancellationToken);

        await Assert.That(context.Registry.IsInstalled("demo")).IsFalse();
        await Assert.That(Directory.Exists(installPath)).IsFalse();
        await Assert.That(context.Ledger.GetRestarts()).IsEmpty();
    }

    /// <summary>
    /// 验证配置受信指纹不可被管理面撤销
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Revoke_ConfigTrustedAuthor_IsIgnored(CancellationToken cancellationToken)
    {
        using var rsa = RSA.Create(2048);
        var fingerprint = FingerprintOf(rsa);
        using var context = new RegistryTestContext(
            new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    TrustedAuthors = [fingerprint]
                }
            },
            withTrustStore: true);

        await context.TrustStore!.RemoveAsync(fingerprint, cancellationToken);

        await Assert.That(context.TrustStore.Contains(fingerprint)).IsTrue();
    }

    /// <summary>
    /// 验证运行时批准的指纹持久化后重新装载仍在
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Approve_PersistsAcrossReload(CancellationToken cancellationToken)
    {
        using var rsa = RSA.Create(2048);
        var fingerprint = FingerprintOf(rsa);
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Strict
            }
        }, withTrustStore: true);

        await context.TrustStore!.AddAsync(fingerprint, "tester", approvedBy: "tester", cancellationToken);

        var reloaded = new FurionPackageTrustStore(context.Options, new TestHelpers.FakeEnvironment(context.TempDirectory));
        await Assert.That(reloaded.Contains(fingerprint)).IsTrue();
        await Assert.That((await Assert.That(reloaded.Entries).HasSingleItem())!.ApprovedBy).IsEqualTo("tester");
    }

    /// <summary>
    /// 验证签名无效直接拒绝且不进入信任三态
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_TamperedSignature_RejectedAsSignatureInvalid(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Strict
            }
        }, withTrustStore: true);
        using var rsa = RSA.Create(2048);
        var packageSha256 = TestHelpers.PackageDigest(("demo.dll", "stub"));
        var authorJson = $$"""{"id":"demo","name":"演示","version":"1.0.0","entry":"demo.dll","packageSha256":"{{packageSha256}}"}""";
        var entrySha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("stub")));
        var signature = s_signer.Sign(authorJson, entrySha256, rsa, "tester", DateTimeOffset.UnixEpoch);
        var packagedJson = JsonSerializer.Serialize(new { id = "demo", name = "篡改", version = "1.0.0", entry = "demo.dll", targetFurionVersion = "6", nugetPackages = new Dictionary<string, string> { ["A"] = "1.0.0" }, targetFrameworks = new[] { "net11.0" }, packageSha256, signature });

        var exception = (await Assert.That(async () => await
            context.Registry.InstallAsync(TestHelpers.Package(("furion-plugin.json", packagedJson), ("demo.dll", "stub")), new FurionInstallOptions(), cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.signature_invalid");
    }

    /// <summary>
    /// 验证 config 受信签名包可占用官方命名空间前缀
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_ConfigTrustedSignedOfficialPrefix_Allowed(CancellationToken cancellationToken)
    {
        using var rsa = RSA.Create(2048);
        var fingerprint = FingerprintOf(rsa);
        using var context = new RegistryTestContext(
            new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    PackageTrustPolicy = FurionPackageTrustPolicy.Strict,
                    TrustedAuthors = [fingerprint]
                }
            },
            withTrustStore: true);
        var (package, _) = await SignedPackage(rsa, AuthorFields("furion-demo", entry: "furion-demo.dll"));

        var chain = await context.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        var record = (await Assert.That(chain).HasSingleItem())!;
        await Assert.That(record.PluginId).IsEqualTo("furion-demo");
        await Assert.That(record.TrustStatus).IsEqualTo(FurionPackageTrustStatus.Trusted);
    }

    /// <summary>
    /// 验证 config 受信签名包可升级官方命名空间前缀包
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Upgrade_ConfigTrustedSignedOfficialPrefix_Allowed(CancellationToken cancellationToken)
    {
        using var rsa = RSA.Create(2048);
        var fingerprint = FingerprintOf(rsa);
        using var context = new RegistryTestContext(
            new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    PackageTrustPolicy = FurionPackageTrustPolicy.Strict,
                    TrustedAuthors = [fingerprint]
                }
            },
            withTrustStore: true);
        var (version1, _) = await SignedPackage(rsa, AuthorFields("furion-demo", entry: "furion-demo.dll"));
        await context.Registry.InstallAsync(version1, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        var (version2, _) = await SignedPackage(rsa, AuthorFields("furion-demo", version: "1.0.1", entry: "furion-demo.dll"));
        var chain = await context.Registry.UpgradeAsync(version2, new FurionInstallOptions(), cancellationToken);

        var record = (await Assert.That(chain).HasSingleItem())!;
        await Assert.That(record.PluginId).IsEqualTo("furion-demo");
        await Assert.That(record.Manifest.Version).IsEqualTo("1.0.1");
    }

    /// <summary>
    /// 验证运行时批准的来源不能占用官方命名空间前缀
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_AdminApprovedOfficialPrefix_RejectedAsIdReserved(CancellationToken cancellationToken)
    {
        using var rsa = RSA.Create(2048);
        var fingerprint = FingerprintOf(rsa);
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Strict
            }
        }, withTrustStore: true);
        await context.TrustStore!.AddAsync(fingerprint, "tester", approvedBy: "tester", cancellationToken);
        var (package, _) = await SignedPackage(rsa, AuthorFields("furion-demo", entry: "furion-demo.dll"));

        var exception = (await Assert.That(async () => await
            context.Registry.InstallAsync(package, new FurionInstallOptions(), cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.id_reserved");
    }

    /// <summary>
    /// 验证告警策略下未签名与不受信包占用前缀被拒
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_UnsignedOrUntrustedOfficialPrefix_RejectedAsIdReserved(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Warn
            }
        }, withTrustStore: true);

        var unsigned = (await Assert.That(async () => await
            context.Registry.InstallAsync(TestHelpers.PackageWithManifest(TestHelpers.Manifest("furion-demo")), new FurionInstallOptions(), cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(unsigned.Code).IsEqualTo("plugin.id_reserved");

        using var rsa = RSA.Create(2048);
        var (package, _) = await SignedPackage(rsa, AuthorFields("furion-demo", entry: "furion-demo.dll"));
        var untrusted = (await Assert.That(async () => await
            context.Registry.InstallAsync(package, new FurionInstallOptions(), cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;
        await Assert.That(untrusted.Code).IsEqualTo("plugin.id_reserved");
    }

    /// <summary>
    /// 验证随宿主分发通道可占用官方命名空间前缀
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TryInstallBundled_OfficialPrefix_Allowed(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Warn
            }
        }, withTrustStore: true);

        var installed = await context.Registry.TryInstallBundledAsync(TestHelpers.PackageWithManifest(TestHelpers.Manifest("furion-demo")), cancellationToken);

        await Assert.That(installed).IsTrue();
        await Assert.That(context.Registry.IsInstalled("furion-demo")).IsTrue();
    }

    /// <summary>
    /// 验证严格生产空受信库下随包分发未签名包按通道信任安装
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TryInstallBundled_StrictProductionEmptyStore_Unsigned_InstallsOnChannelTrust(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Strict
            }
        }, withTrustStore: true, environmentName: "Production");

        var installed = await context.Registry.TryInstallBundledAsync(TestHelpers.PackageWithManifest(Manifest("bundle-unsigned")), cancellationToken);

        await Assert.That(installed).IsTrue();
        var record = context.Registry.Find("bundle-unsigned");
        await Assert.That(record).IsNotNull();
        await Assert.That(record.Signed).IsFalse();
        await Assert.That(record.TrustStatus).IsEqualTo(FurionPackageTrustStatus.Unsigned);
    }

    /// <summary>
    /// 验证非通道未签名包在严格生产空受信库下仍被拒
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_StrictProductionEmptyStore_UnsignedNonChannel_StillRejected(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Strict
            }
        }, withTrustStore: true, environmentName: "Production");

        var exception = (await Assert.That(async () => await
            context.Registry.InstallAsync(TestHelpers.PackageWithManifest(Manifest("remote-unsigned")), new FurionInstallOptions(), cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.trust_unsigned");
    }

    /// <summary>
    /// 验证严格策略下随包分发的不受信签名包按通道信任安装
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TryInstallBundled_StrictUntrustedSigned_InstallsOnChannelTrust(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Strict
            }
        }, withTrustStore: true, environmentName: "Production");
        using var rsa = RSA.Create(2048);
        var (package, _) = await SignedPackage(rsa, "bundle-untrusted");

        var installed = await context.Registry.TryInstallBundledAsync(package, cancellationToken);

        await Assert.That(installed).IsTrue();
        var record = context.Registry.Find("bundle-untrusted");
        await Assert.That(record).IsNotNull();
        await Assert.That(record.Signed).IsTrue();
        await Assert.That(record.TrustStatus).IsEqualTo(FurionPackageTrustStatus.Untrusted);
    }

    /// <summary>
    /// 验证随包分发通道的损坏签名仍按签名无效拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task TryInstallBundled_TamperedSignature_RejectedAsSignatureInvalid(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Strict
            }
        }, withTrustStore: true, environmentName: "Production");
        using var rsa = RSA.Create(2048);
        var packageSha256 = TestHelpers.PackageDigest(("demo.dll", "stub"));
        var authorJson = $$"""{"id":"demo","name":"演示","version":"1.0.0","entry":"demo.dll","packageSha256":"{{packageSha256}}"}""";
        var entrySha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("stub")));
        var signature = s_signer.Sign(authorJson, entrySha256, rsa, "tester", DateTimeOffset.UnixEpoch);
        var packagedJson = JsonSerializer.Serialize(new { id = "demo", name = "篡改", version = "1.0.0", entry = "demo.dll", targetFurionVersion = "6", nugetPackages = new Dictionary<string, string> { ["A"] = "1.0.0" }, targetFrameworks = new[] { "net11.0" }, packageSha256, signature });

        var exception = (await Assert.That(async () => await
            context.Registry.TryInstallBundledAsync(TestHelpers.Package(("furion-plugin.json", packagedJson), ("demo.dll", "stub")), cancellationToken)).ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.signature_invalid");
    }

    /// <summary>
    /// 验证严格生产空受信库下管理员一次性放行未签名包并安装激活
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_AllowUnsigned_StrictProduction_Unsigned_InstallsAndActivates(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Strict
            }
        }, withTrustStore: true, environmentName: "Production");

        var chain = await context.Registry.InstallAsync(TestHelpers.PackageWithManifest(Manifest("adhoc-unsigned")), new FurionInstallOptions { ActivateAfterInstall = true, AllowUnsigned = true }, cancellationToken);
        var record = (await Assert.That(chain).HasSingleItem())!;

        await Assert.That(record.Signed).IsFalse();
        await Assert.That(record.TrustStatus).IsEqualTo(FurionPackageTrustStatus.Unsigned);
    }

    /// <summary>
    /// 验证一次性放行未签名不授予官方命名空间前缀
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_AllowUnsigned_DoesNotGrantOfficialPrefix(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Strict
            }
        }, withTrustStore: true, environmentName: "Production");

        var exception = (await Assert.That(async () => await
            context.Registry.InstallAsync(TestHelpers.PackageWithManifest(Manifest("furion-adhoc")), new FurionInstallOptions { AllowUnsigned = true }, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.id_reserved");
    }

    /// <summary>
    /// 验证一次性放行未签名不授予特权挂载槽位
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_AllowUnsigned_DoesNotGrantMountSlot(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Strict
            }
        }, withTrustStore: true, environmentName: "Production");
        var fields = new Dictionary<string, object?>
        {
            ["id"] = "site-root",
            ["name"] = "site-root",
            ["version"] = "1.0.0",
            ["shape"] = "frontend",
            ["mountAt"] = "root",
            ["frontend"] = new Dictionary<string, object?> { ["path"] = "wwwroot", ["entry"] = "index.html" },
            ["targetFurionVersion"] = "6",
            ["nugetPackages"] = new Dictionary<string, string> { ["A"] = "1.0.0" },
            ["targetFrameworks"] = new[] { "net11.0" }
        };
        var package = TestHelpers.Package(("furion-plugin.json", JsonSerializer.Serialize(fields)));

        var exception = (await Assert.That(async () => await
            context.Registry.InstallAsync(package, new FurionInstallOptions { AllowUnsigned = true }, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.id_reserved");
    }

    /// <summary>
    /// 验证非通道未签名包占用保留前缀时拒绝并带否认细节
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_ReservedPrefix_DefaultRejectedWithIdentityDenial(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Strict
            }
        }, withTrustStore: true, environmentName: "Production");

        var exception = (await Assert.That(async () => await
            context.Registry.InstallAsync(TestHelpers.PackageWithManifest(Manifest("furion-adhoc")), new FurionInstallOptions { AllowUnsigned = true }, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.id_reserved");
        var denial = (await Assert.That(exception.Details).IsTypeOf<FurionReservedIdentityDenial>())!;
        await Assert.That(denial.PluginId).IsEqualTo("furion-adhoc");
        await Assert.That(denial.Reason).IsEqualTo(FurionReservedIdentityDenial.ReservedPrefix);
    }

    /// <summary>
    /// 验证管理员强制保留前缀后安装并发布审计事件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_ReservedPrefix_Override_InstallsAndEmitsAudit(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Strict
            }
        }, withTrustStore: true, environmentName: "Production");
        var events = new List<FurionReservedIdentityOverriddenEvent>();
        using var subscription = context.Bus.Subscribe<FurionReservedIdentityOverriddenEvent>((raised, _) => { events.Add(raised); return Task.CompletedTask; });

        var chain = await context.Registry.InstallAsync(TestHelpers.PackageWithManifest(Manifest("furion-adhoc")), new FurionInstallOptions { AllowUnsigned = true, OverrideReservedIdentity = true, AuditOperator = "admin" }, cancellationToken);

        await Assert.That((await Assert.That(chain).HasSingleItem())!.PluginId).IsEqualTo("furion-adhoc");
        var audit = (await Assert.That(events).HasSingleItem())!;
        await Assert.That(audit.PluginId).IsEqualTo("furion-adhoc");
        await Assert.That(audit.Reason).IsEqualTo(FurionReservedIdentityDenial.ReservedPrefix);
        await Assert.That(audit.OperatorName).IsEqualTo("admin");
    }

    /// <summary>
    /// 验证非通道未签名包声明特权挂载槽时拒绝并带否认细节
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_ReservedMountSlot_DefaultRejectedWithIdentityDenial(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Strict
            }
        }, withTrustStore: true, environmentName: "Production");
        var package = UnsignedFrontendPackage("site-root", "root");

        var exception = (await Assert.That(async () => await
            context.Registry.InstallAsync(package, new FurionInstallOptions { AllowUnsigned = true }, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.id_reserved");
        var denial = (await Assert.That(exception.Details).IsTypeOf<FurionReservedIdentityDenial>())!;
        await Assert.That(denial.PluginId).IsEqualTo("site-root");
        await Assert.That(denial.Reason).IsEqualTo(FurionReservedIdentityDenial.ReservedMountSlot);
    }

    /// <summary>
    /// 验证管理员强制特权挂载槽后安装激活
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_ReservedMountSlot_Override_Installs(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Strict
            }
        }, withTrustStore: true, environmentName: "Production");
        var events = new List<FurionReservedIdentityOverriddenEvent>();
        using var subscription = context.Bus.Subscribe<FurionReservedIdentityOverriddenEvent>((raised, _) => { events.Add(raised); return Task.CompletedTask; });

        var chain = await context.Registry.InstallAsync(UnsignedFrontendPackage("site-root", "root"), new FurionInstallOptions { AllowUnsigned = true, OverrideReservedIdentity = true }, cancellationToken);

        await Assert.That((await Assert.That(chain).HasSingleItem())!.PluginId).IsEqualTo("site-root");
        await Assert.That((await Assert.That(events).HasSingleItem())!.Reason).IsEqualTo(FurionReservedIdentityDenial.ReservedMountSlot);
    }

    /// <summary>
    /// 验证强制覆盖保留身份后大脑自身标识仍被拒
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_BrainId_OverrideStillRejected(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Strict
            }
        }, withTrustStore: true, environmentName: "Production");

        var exception = (await Assert.That(async () => await
            context.Registry.InstallAsync(TestHelpers.PackageWithManifest(Manifest(FurionDefaults.BrainId)), new FurionInstallOptions { OverrideReservedIdentity = true, AllowUnsigned = true }, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.id_reserved");
    }

    /// <summary>
    /// 验证升级透传保留身份强制并升到目标版本
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Upgrade_OverrideReservedIdentity_UpdatesVersion(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Strict
            }
        }, withTrustStore: true, environmentName: "Production");
        await context.Registry.InstallAsync(TestHelpers.PackageWithManifest(Manifest("furion-adhoc")), new FurionInstallOptions { AllowUnsigned = true, OverrideReservedIdentity = true }, cancellationToken);

        var upgraded = TestHelpers.PackageWithManifest(new FurionPluginManifest
        {
            Id = "furion-adhoc",
            Name = "furion-adhoc",
            Version = "1.0.1",
            Entry = "furion-adhoc.dll",
            TargetFurionVersion = "6",
            NuGetPackages = new Dictionary<string, string> { ["A"] = "1.0.0" },
            TargetFrameworks = ["net11.0"]
        });
        var chain = await context.Registry.UpgradeAsync(upgraded, new FurionInstallOptions { AllowUnsigned = true, OverrideReservedIdentity = true }, cancellationToken);

        await Assert.That((await Assert.That(chain).HasSingleItem())!.Manifest.Version).IsEqualTo("1.0.1");
    }

    /// <summary>
    /// 验证未定义信任策略按 Strict 判定拒绝未签名包
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UnknownPolicy_FailsClosed(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = (FurionPackageTrustPolicy)0
            }
        }, withTrustStore: true);

        var exception = (await Assert.That(async () => await
            context.Registry.InstallAsync(TestHelpers.PackageWithManifest(Manifest("unknown-policy")), new FurionInstallOptions(), cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.trust_unsigned");
    }

    /// <summary>
    /// 构造未签名前端特权槽包
    /// </summary>
    /// <param name="id">插件标识</param>
    /// <param name="mountAt">挂载槽位</param>
    /// <returns>包流</returns>
    private static MemoryStream UnsignedFrontendPackage(string id, string mountAt)
    {
        var fields = new Dictionary<string, object?>
        {
            ["id"] = id,
            ["name"] = id,
            ["version"] = "1.0.0",
            ["shape"] = "frontend",
            ["mountAt"] = mountAt,
            ["frontend"] = new Dictionary<string, object?> { ["path"] = "wwwroot", ["entry"] = "index.html" },
            ["targetFurionVersion"] = "6",
            ["nugetPackages"] = new Dictionary<string, string> { ["A"] = "1.0.0" },
            ["targetFrameworks"] = new[] { "net11.0" }
        };
        return TestHelpers.Package(("furion-plugin.json", JsonSerializer.Serialize(fields)));
    }

    /// <summary>
    /// 验证不受信包声明特权挂载槽位被拒
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_UntrustedMountSlot_RejectedAsIdReserved(CancellationToken cancellationToken)
    {
        using var rsa = RSA.Create(2048);
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Warn
            }
        }, withTrustStore: true);

        foreach (var mount in new[] { "root", "admin" })
        {
            var (package, _) = await SignedPackage(rsa, AuthorFields("site-" + mount, mountAt: mount));
            var exception = (await Assert.That(async () => await
                context.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;
            await Assert.That(exception.Code).IsEqualTo("plugin.id_reserved");
        }
    }

    /// <summary>
    /// 验证 config 受信签名包可占用特权挂载槽位
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_ConfigTrustedMountSlot_Allowed(CancellationToken cancellationToken)
    {
        using var rsa = RSA.Create(2048);
        var fingerprint = FingerprintOf(rsa);
        using var context = new RegistryTestContext(
            new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    PackageTrustPolicy = FurionPackageTrustPolicy.Strict,
                    TrustedAuthors = [fingerprint]
                }
            },
            withTrustStore: true);
        var (package, _) = await SignedPackage(rsa, AuthorFields("site", mountAt: "root"));

        var chain = await context.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        await Assert.That((await Assert.That(chain).HasSingleItem())!.PluginId).IsEqualTo("site");
        await Assert.That(context.Registry.ActiveRootMountPluginId).IsEqualTo("site");
    }

    /// <summary>
    /// 验证 config 来源条目为静态受信且不可被管理面删除
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ConfigTrusted_EntrySourceIsConfigAndNotRemovable(CancellationToken cancellationToken)
    {
        using var rsa = RSA.Create(2048);
        var fingerprint = FingerprintOf(rsa);
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                TrustedAuthors = [fingerprint]
            }
        }, withTrustStore: true);

        var entry = (await Assert.That(context.TrustStore!.Entries).HasSingleItem())!;
        await Assert.That(entry.Source).IsEqualTo(FurionAuthorTrustEntry.ConfigSource);

        await context.TrustStore.RemoveAsync(fingerprint, cancellationToken);

        await Assert.That(context.TrustStore.Contains(fingerprint)).IsTrue();
    }

    /// <summary>
    /// 验证运行时批准条目可撤销且 config 静态来源不受影响
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Approve_ThenRevoke_AdminEntry_RoundTrips(CancellationToken cancellationToken)
    {
        using var rsa = RSA.Create(2048);
        var fingerprint = FingerprintOf(rsa);
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                TrustedAuthors = [fingerprint]
            }
        }, withTrustStore: true);
        using var otherRsa = RSA.Create(2048);
        var otherFingerprint = FingerprintOf(otherRsa);

        await context.TrustStore!.AddAsync(otherFingerprint, "tester", approvedBy: "tester", cancellationToken);

        var approved = context.TrustStore.Entries.Single(entry => string.Equals(entry.Fingerprint, otherFingerprint, StringComparison.OrdinalIgnoreCase));
        await Assert.That(approved.Source).IsEqualTo("admin");
        await Assert.That(approved.Label).IsEqualTo("tester");

        await context.TrustStore.RemoveAsync(otherFingerprint, cancellationToken);

        await Assert.That(context.TrustStore.Entries).DoesNotContain(entry => string.Equals(entry.Fingerprint, otherFingerprint, StringComparison.OrdinalIgnoreCase));

        await context.TrustStore.RemoveAsync(fingerprint, cancellationToken);

        await Assert.That(context.TrustStore.Entries).Contains(entry => string.Equals(entry.Fingerprint, fingerprint, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 验证不受信系统级包占用官方前缀仍被拒
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_UntrustedSystemOfficial_RejectedAsIdReserved(CancellationToken cancellationToken)
    {
        using var rsa = RSA.Create(2048);
        using var context = new RegistryTestContext(new FurionOptions
        {
            PluginHost = new FurionPluginHostOptions
            {
                PackageTrustPolicy = FurionPackageTrustPolicy.Warn
            }
        }, withTrustStore: true);
        var (package, _) = await SignedPackage(rsa, AuthorFields("furion-demo", entry: "furion-demo.dll", system: true));

        var exception = (await Assert.That(async () => await
            context.Registry.InstallAsync(package, new FurionInstallOptions(), cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.id_reserved");
    }

    /// <summary>
    /// 构造最小插件清单
    /// </summary>
    /// <param name="id">插件标识</param>
    /// <returns>插件清单</returns>
    private static FurionPluginManifest Manifest(string id) => new()
    {
        Id = id,
        Name = id,
        Version = "1.0.0",
        Entry = id + ".dll",
        TargetFurionVersion = "6",
        NuGetPackages = new Dictionary<string, string> { ["A"] = "1.0.0" },
        TargetFrameworks = ["net11.0"]
    };

    /// <summary>
    /// 计算公钥指纹
    /// </summary>
    /// <param name="rsa">RSA 密钥</param>
    /// <returns>大写十六进制指纹</returns>
    private static string FingerprintOf(RSA rsa) => Convert.ToHexString(SHA256.HashData(rsa.ExportSubjectPublicKeyInfo()));

    /// <summary>
    /// 构造当前版本自签名插件包
    /// </summary>
    /// <param name="rsa">RSA 密钥</param>
    /// <param name="id">插件标识</param>
    /// <returns>包流与指纹</returns>
    private static async Task<(MemoryStream Package, string Fingerprint)> SignedPackage(RSA rsa, string id)
    {
        var packageSha256 = await TestHelpers.PackageDigestAsync((id + ".dll", "stub"));
        var authorJson = $$"""{"id":"{{id}}","name":"演示","version":"1.0.0","entry":"{{id}}.dll","targetFurionVersion":"6","nugetPackages":{"A":"1.0.0"},"targetFrameworks":["net11.0"],"packageSha256":"{{packageSha256}}"}""";
        var entrySha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("stub")));
        var signature = s_signer.Sign(authorJson, entrySha256, rsa, "tester", DateTimeOffset.UnixEpoch);
        var packagedJson = JsonSerializer.Serialize(new
        {
            id,
            name = "演示",
            version = "1.0.0",
            entry = id + ".dll",
            targetFurionVersion = "6",
            nugetPackages = new Dictionary<string, string> { ["A"] = "1.0.0" },
            targetFrameworks = new[] { "net11.0" },
            packageSha256,
            signature
        });
        return (TestHelpers.Package(("furion-plugin.json", packagedJson), (id + ".dll", "stub")), signature.Fingerprint);
    }

    /// <summary>
    /// 构造参与签名的声明字段
    /// </summary>
    /// <param name="id">插件标识</param>
    /// <param name="version">版本，默认 1.0.0</param>
    /// <param name="entry">入口程序集名，默认空表示纯前端型</param>
    /// <param name="system">是否系统级插件，默认假</param>
    /// <param name="mountAt">路由挂载位置，默认空表示插件自有前缀</param>
    /// <returns>参与签名的声明字段</returns>
    private static Dictionary<string, object?> AuthorFields(string id, string version = "1.0.0", string? entry = null, bool system = false, string? mountAt = null)
    {
        var fields = new Dictionary<string, object?>
        {
            ["id"] = id,
            ["name"] = id,
            ["version"] = version
        };
        if (entry is not null)
        {
            fields["entry"] = entry;
        }

        if (system)
        {
            fields["system"] = true;
        }

        if (mountAt is not null)
        {
            fields["shape"] = "frontend";
            fields["mountAt"] = mountAt;
            fields["frontend"] = new Dictionary<string, object?> { ["path"] = "wwwroot", ["entry"] = "index.html" };
        }

        return fields;
    }

    /// <summary>
    /// 按声明字段构造自签名插件包
    /// </summary>
    /// <param name="rsa">RSA 密钥</param>
    /// <param name="authorFields">参与签名的声明字段</param>
    /// <param name="files">包内附加文件，入口程序集缺失时补占位内容</param>
    /// <returns>包流与指纹</returns>
    private static async Task<(MemoryStream Package, string Fingerprint)> SignedPackage(RSA rsa, Dictionary<string, object?> authorFields, params (string Name, string Content)[] files)
    {
        var entries = new List<(string Path, string Content)>();
        foreach (var file in files)
        {
            entries.Add((file.Name, file.Content));
        }

        var entryName = authorFields.TryGetValue("entry", out var entryValue) ? entryValue as string : null;
        if (!string.IsNullOrEmpty(entryName) && !entries.Any(entry => entry.Path == entryName))
        {
            entries.Add((entryName, "stub"));
        }

        string? entrySha256 = null;
        if (!string.IsNullOrEmpty(entryName))
        {
            entrySha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(entries.First(entry => entry.Path == entryName).Content)));
        }

        var packageSha256 = await TestHelpers.PackageDigestAsync([.. entries]);
        authorFields["packageSha256"] = packageSha256;
        authorFields["targetFurionVersion"] = "6";
        authorFields["nugetPackages"] = new Dictionary<string, string> { ["A"] = "1.0.0" };
        authorFields["targetFrameworks"] = new[] { "net11.0" };
        var signature = s_signer.Sign(JsonSerializer.Serialize(authorFields), entrySha256, rsa, "tester", DateTimeOffset.UnixEpoch);
        var manifestFields = new Dictionary<string, object?>(authorFields)
        {
            ["signature"] = signature
        };
        entries.Insert(0, ("furion-plugin.json", JsonSerializer.Serialize(manifestFields)));
        return (TestHelpers.Package([.. entries]), signature.Fingerprint);
    }
}
