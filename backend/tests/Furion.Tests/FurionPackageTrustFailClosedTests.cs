// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

extern alias FurionPack;
using FurionPack::Furion.Pack;
using Furion.Plugins.Registry;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 未装配受信库时信任裁决 fail-closed 的测试
/// </summary>
/// <remarks>
/// 覆盖 Strict 生产态下未签名与自签名包一律拒绝，Warn 与开发模式放行并警告。
/// 未装配受信库即无法建立作者信任，缺库视同无法建立信任。
/// </remarks>
public sealed class FurionPackageTrustFailClosedTests
{
    /// <summary>
    /// 共享的签名器实例
    /// </summary>
    private static readonly FurionPackageSigner s_signer = new();

    /// <summary>
    /// 验证未显式配置时信任策略默认是 Strict
    /// </summary>
    /// <remarks>
    /// 默认值一旦放宽成 Warn，生产宿主会在无人配置时放行未签名包。
    /// </remarks>
    [Test]
    public async Task DefaultOptions_TrustPolicy_IsStrict()
    {
        var options = new FurionOptions();

        await Assert.That(options.PluginHost.PackageTrustPolicy).IsEqualTo(FurionPackageTrustPolicy.Strict);
    }

    /// <summary>
    /// Strict 策略未装配受信库时未签名包被拒
    /// </summary>
    /// <param name="environmentName">宿主环境名</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments("Production")]
    [Arguments("Development")]
    public async Task Strict_NoTrustStore_Unsigned_Rejected(string environmentName, CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(
            new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    PackageTrustPolicy = FurionPackageTrustPolicy.Strict,
                },
            },
            environmentName: environmentName,
            withTrustStore: false);

        var exception = (await Assert.That(async () => await
            context.Registry.InstallAsync(TestHelpers.PackageWithManifest(TestHelpers.Manifest("demo")), new FurionInstallOptions(), cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.trust_unsigned");
    }

    /// <summary>
    /// Strict 生产态未装配受信库时自签名包被拒，不判受信
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StrictProduction_NoTrustStore_SelfSigned_Rejected(CancellationToken cancellationToken)
    {
        using var rsa = RSA.Create(2048);
        using var context = new RegistryTestContext(
            new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    PackageTrustPolicy = FurionPackageTrustPolicy.Strict,
                },
            },
            environmentName: "Production",
            withTrustStore: false);
        var (package, _) = await SignedPackage(rsa, "demo");

        var exception = (await Assert.That(async () => await
            context.Registry.InstallAsync(package, new FurionInstallOptions(), cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.trust_untrusted");
    }

    /// <summary>
    /// Warn 生产态未装配受信库时未签名包放行并标记未签名
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task WarnProduction_NoTrustStore_Unsigned_Allowed(CancellationToken cancellationToken)
    {
        using var context = new RegistryTestContext(
            new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    PackageTrustPolicy = FurionPackageTrustPolicy.Warn,
                },
            },
            environmentName: "Production",
            withTrustStore: false);

        var chain = await context.Registry.InstallAsync(TestHelpers.PackageWithManifest(TestHelpers.Manifest("demo")), new FurionInstallOptions(), cancellationToken);
        var record = (await Assert.That(chain).HasSingleItem())!;

        await Assert.That(record.Signed).IsFalse();
        await Assert.That(record.TrustStatus).IsEqualTo(FurionPackageTrustStatus.Unsigned);
    }

    /// <summary>
    /// Warn 生产态未装配受信库时自签名包放行但不记为受信
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task WarnProduction_NoTrustStore_SelfSigned_AllowedAsUntrusted(CancellationToken cancellationToken)
    {
        using var rsa = RSA.Create(2048);
        using var context = new RegistryTestContext(
            new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    PackageTrustPolicy = FurionPackageTrustPolicy.Warn,
                },
            },
            environmentName: "Production",
            withTrustStore: false);
        var (package, _) = await SignedPackage(rsa, "demo");

        var chain = await context.Registry.InstallAsync(package, new FurionInstallOptions(), cancellationToken);
        var record = (await Assert.That(chain).HasSingleItem())!;

        await Assert.That(record.Signed).IsTrue();
        await Assert.That(record.TrustStatus).IsEqualTo(FurionPackageTrustStatus.Untrusted);
    }

    /// <summary>
    /// Warn 策略未装配受信库时非通道插件不得占用特权挂载槽位
    /// </summary>
    /// <param name="environmentName">宿主环境名</param>
    /// <param name="rootMountId">特权挂载标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments("Production", "site-root")]
    [Arguments("Development", "site-dev")]
    public async Task Warn_NoTrustStore_RootMountClaim_RejectedAsIdReserved(string environmentName, string rootMountId, CancellationToken cancellationToken)
    {
        using var rsa = RSA.Create(2048);
        using var context = new RegistryTestContext(
            new FurionOptions
            {
                PluginHost = new FurionPluginHostOptions
                {
                    PackageTrustPolicy = FurionPackageTrustPolicy.Warn,
                },
            },
            environmentName: environmentName,
            withTrustStore: false);
        var package = await RootMountPackage(rsa, rootMountId);

        var exception = (await Assert.That(async () => await
            context.Registry.InstallAsync(package, new FurionInstallOptions(), cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.id_reserved");
    }

    /// <summary>
    /// 构造声明 root 挂载槽的当前版本自签名前端包
    /// </summary>
    /// <param name="rsa">RSA 密钥</param>
    /// <param name="id">插件标识</param>
    /// <returns>包流</returns>
    private static async Task<MemoryStream> RootMountPackage(RSA rsa, string id)
    {
        var fields = new Dictionary<string, object?>
        {
            ["id"] = id,
            ["name"] = id,
            ["version"] = "1.0.0",
            ["shape"] = "frontend",
            ["mountAt"] = "root",
            ["frontend"] = new Dictionary<string, object?> { ["path"] = "wwwroot", ["entry"] = "index.html" }
        };
        fields["packageSha256"] = await TestHelpers.PackageDigestAsync();
        fields["targetFurionVersion"] = "6";
        fields["nugetPackages"] = new Dictionary<string, string> { ["A"] = "1.0.0" };
        fields["targetFrameworks"] = new[] { "net11.0" };
        var signature = s_signer.Sign(JsonSerializer.Serialize(fields), null, rsa, "tester", DateTimeOffset.UnixEpoch);
        fields["signature"] = signature;
        return TestHelpers.Package(("furion-plugin.json", JsonSerializer.Serialize(fields)));
    }

    /// <summary>
    /// 构造当前版本自签名插件包
    /// </summary>
    /// <param name="rsa">RSA 密钥</param>
    /// <param name="id">插件标识</param>
    /// <returns>包流与指纹</returns>
    private static async Task<(MemoryStream Package, string Fingerprint)> SignedPackage(RSA rsa, string id)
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
        return (TestHelpers.Package(("furion-plugin.json", packagedJson), (id + ".dll", "stub")), signature.Fingerprint);
    }
}
