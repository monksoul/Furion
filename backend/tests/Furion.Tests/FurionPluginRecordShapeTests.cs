// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 插件记录信任状态形状测试
/// </summary>
/// <remarks>
/// 是否携带作者签名只能由签名信息派生，不能单独赋值。
/// 派生结果在状态变化与路径迁移后保持不变。
/// </remarks>
public sealed class FurionPluginRecordShapeTests
{
    /// <summary>
    /// 验证签名标记只由签名信息派生
    /// </summary>
    [Test]
    public async Task Record_TrustStateComesOnlyFromSignature()
    {
        var property = typeof(FurionPluginRecord).GetProperty(nameof(FurionPluginRecord.Signed));

        await Assert.That(property).IsNotNull();
        await Assert.That(property!.SetMethod).IsNull()
            .Because("the signed flag must be derived from Signature and must not be assignable.");

        var record = CreateRecord();
        await Assert.That(record.Signed).IsFalse();

        var signed = record with { Signature = CreateSignature() };
        await Assert.That(signed.Signed).IsTrue();

        var cleared = signed with { Signature = null };
        await Assert.That(cleared.Signed).IsFalse();
    }

    /// <summary>
    /// 创建插件记录
    /// </summary>
    /// <returns>未签名的插件记录</returns>
    private static FurionPluginRecord CreateRecord() => new()
    {
        PluginId = "demo",
        Manifest = TestHelpers.Manifest("demo"),
        State = FurionPluginState.Enabled,
        InstallPath = "/srv/demo",
        InstalledAtUtc = DateTimeOffset.UnixEpoch
    };

    /// <summary>
    /// 创建作者签名
    /// </summary>
    /// <returns>作者签名</returns>
    private static FurionPluginSignature CreateSignature() => new()
    {
        Algorithm = "RSA-SHA256",
        Fingerprint = new string('A', 64),
        Signer = "tester <tester@furion.net>",
        SignedAtUtc = DateTimeOffset.UnixEpoch,
        PublicKey = "AA==",
        Value = "AA=="
    };
}
