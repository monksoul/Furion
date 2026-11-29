// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Security.Cryptography;

namespace Furion.Tests;

/// <summary>
/// 受信库落盘文件来源伪造的测试
/// </summary>
/// <remarks>
/// config 来源只由宿主配置生成。
/// 落盘文件的 source 字段不参与来源判定。
/// </remarks>
public sealed class FurionPackageTrustStoreSourceForgeryTests
{
    /// <summary>
    /// 落盘文件伪造 config 来源时按 admin 降级，管理面可删除
    /// </summary>
    /// <remarks>
    /// 落盘文件声明 config 来源的条目按 admin 来源装载，管理面可以撤销。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PersistedConfigSource_IsDowngradedToAdmin(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var environment = new TestHelpers.FakeEnvironment(directory);
            var trustDirectory = Path.Combine(directory, "furion-data", "trust");
            _ = Directory.CreateDirectory(trustDirectory);
            using var rsa = RSA.Create(2048);
            var fingerprint = Convert.ToHexString(SHA256.HashData(rsa.ExportSubjectPublicKeyInfo()));
            var forged = $$"""
            {
              "entries": [
                {
                  "fingerprint": "{{fingerprint}}",
                  "label": "forged-config",
                  "addedAtUtc": "2026-01-01T00:00:00+00:00",
                  "source": "config",
                  "approvedBy": "forged"
                }
              ]
            }
            """;
            await File.WriteAllTextAsync(Path.Combine(trustDirectory, "authorized-keys.json"), forged, cancellationToken);

            var store = new FurionPackageTrustStore(new FurionOptions(), environment, logger: NullLogger<FurionPackageTrustStore>.Instance);

            var entry = (await Assert.That(store.Entries).HasSingleItem())!;
            await Assert.That(entry.Source).IsEqualTo(FurionAuthorTrustEntry.AdminSource);

            await store.RemoveAsync(fingerprint, cancellationToken);

            await Assert.That(store.Contains(fingerprint)).IsFalse();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 落盘文件伪造 config 来源时不会被判定为静态受信作者
    /// </summary>
    /// <remarks>
    /// 按 admin 来源装载的条目不是静态受信作者，不占特权槽位。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PersistedConfigSource_IsNotConfigTrustedAuthor(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var environment = new TestHelpers.FakeEnvironment(directory);
            var trustDirectory = Path.Combine(directory, "furion-data", "trust");
            _ = Directory.CreateDirectory(trustDirectory);
            using var rsa = RSA.Create(2048);
            var fingerprint = Convert.ToHexString(SHA256.HashData(rsa.ExportSubjectPublicKeyInfo()));
            await File.WriteAllTextAsync(
                Path.Combine(trustDirectory, "authorized-keys.json"),
                $$"""{"entries":[{"fingerprint":"{{fingerprint}}","source":"config"}]}""",
                cancellationToken);

            var store = new FurionPackageTrustStore(new FurionOptions(), environment, logger: NullLogger<FurionPackageTrustStore>.Instance);

            await Assert.That(store.Entries).Contains(entry => entry.Source == FurionAuthorTrustEntry.AdminSource);
            await Assert.That(store.Entries).DoesNotContain(entry => entry.Source == FurionAuthorTrustEntry.ConfigSource);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }
}
