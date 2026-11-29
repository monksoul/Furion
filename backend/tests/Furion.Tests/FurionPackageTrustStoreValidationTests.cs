// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 受信作者指纹写入校验的测试
/// </summary>
/// <remarks>
/// 受信指纹是作者公钥 SPKI DER 的 SHA-256 摘要，固定 64 个十六进制字符。
/// 入口拒绝格式不合法的指纹。
/// </remarks>
public sealed class FurionPackageTrustStoreValidationTests
{
    /// <summary>
    /// 非法指纹写入时抛出参数异常且不落盘
    /// </summary>
    /// <remarks>
    /// 异常的参数名为 fingerprint，受信库不写入条目。
    /// </remarks>
    /// <param name="fingerprint">非法指纹</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments("ABCDEF")]
    [Arguments("012345678901234567890123456789012345678901234567890123456789012")]
    [Arguments("01234567890123456789012345678901234567890123456789012345678901234")]
    [Arguments("G123456789012345678901234567890123456789012345678901234567890123")]
    [Arguments("012345678901234567890123456789012345678901234567890123456789012 ")]
    [Arguments("")]
    [Arguments("   ")]
    public async Task AddAsync_MalformedFingerprint_ThrowsAndDoesNotPersist(string fingerprint, CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var environment = new TestHelpers.FakeEnvironment(directory);
            var store = new FurionPackageTrustStore(new FurionOptions(), environment, logger: NullLogger<FurionPackageTrustStore>.Instance);

            var exception = (await Assert.That(async () => await store.AddAsync(fingerprint, "tester", "tester", cancellationToken)).ThrowsExactly<ArgumentException>())!;

            await Assert.That(exception.ParamName).IsEqualTo("fingerprint");
            await Assert.That(store.Entries).IsEmpty();
            await Assert.That(File.Exists(Path.Combine(directory, "furion-data", "trust", "authorized-keys.json"))).IsFalse();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 合法小写指纹归一化为大写后写入
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AddAsync_LowercaseHexFingerprint_IsNormalizedAndPersisted(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var environment = new TestHelpers.FakeEnvironment(directory);
            var store = new FurionPackageTrustStore(new FurionOptions(), environment, logger: NullLogger<FurionPackageTrustStore>.Instance);
            var fingerprint = new string('a', 64);

            await store.AddAsync(fingerprint, "tester", "tester", cancellationToken);

            var entry = (await Assert.That(store.Entries).HasSingleItem())!;
            await Assert.That(entry.Fingerprint).IsEqualTo(fingerprint.ToUpperInvariant());
            await Assert.That(store.Contains(fingerprint)).IsTrue();
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }
}
