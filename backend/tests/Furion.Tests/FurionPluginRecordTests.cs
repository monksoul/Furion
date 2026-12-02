// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 插件注册记录的状态切换测试
/// </summary>
/// <remarks>
/// 切换状态保留其余字段不变。
/// 失败摘要为空时清空失败信息。
/// </remarks>
public sealed class FurionPluginRecordTests
{
    /// <summary>
    /// 验证记录不提供复制包装方法
    /// </summary>
    [Test]
    public async Task Record_HasNoCopyWithHelperMethods()
    {
        await Assert.That(typeof(FurionPluginRecord).GetMethod("WithInstallPath", BindingFlags.Public | BindingFlags.Instance)).IsNull();
        await Assert.That(typeof(FurionPluginRecord).GetMethod("WithState", BindingFlags.Public | BindingFlags.Instance)).IsNull();
    }

    /// <summary>
    /// 验证状态切换保留其余字段
    /// </summary>
    [Test]
    public async Task With_KeepsFieldsAndChangesState()
    {
        var record = new FurionPluginRecord
        {
            PluginId = "demo",
            Manifest = TestHelpers.Manifest("demo"),
            State = FurionPluginState.Enabled,
            InstallPath = "path",
            InstalledAtUtc = DateTimeOffset.UtcNow,
            Entry = "demo.dll"
        };

        var failed = record with { State = FurionPluginState.Failed, Failure = "error" };

        await Assert.That(failed.PluginId).IsEqualTo("demo");
        await Assert.That(failed.Manifest).IsSameReferenceAs(record.Manifest);
        await Assert.That(failed.InstallPath).IsEqualTo("path");
        await Assert.That(failed.InstalledAtUtc).IsEqualTo(record.InstalledAtUtc);
        await Assert.That(failed.Entry).IsEqualTo("demo.dll");
        await Assert.That(failed.State).IsEqualTo(FurionPluginState.Failed);
        await Assert.That(failed.Failure).IsEqualTo("error");
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(record.Failure).IsNull();
    }

    /// <summary>
    /// 验证失败摘要为空时清空失败信息
    /// </summary>
    [Test]
    public async Task With_WithoutFailure_ClearsFailure()
    {
        var record = new FurionPluginRecord
        {
            PluginId = "demo",
            Manifest = TestHelpers.Manifest("demo"),
            State = FurionPluginState.Failed,
            InstallPath = "path",
            InstalledAtUtc = DateTimeOffset.UtcNow,
            Failure = "old"
        };

        var enabled = record with { State = FurionPluginState.Enabled, Failure = null };

        await Assert.That(enabled.State).IsEqualTo(FurionPluginState.Enabled);
        await Assert.That(enabled.Failure).IsNull();
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Failed);
        await Assert.That(record.Failure).IsEqualTo("old");
    }

    /// <summary>
    /// 验证复制记录保留签名标记与签名信息
    /// </summary>
    [Test]
    public async Task WithAndInstallPath_PreserveSignedAndSignature()
    {
        var signature = new FurionPluginSignature { Algorithm = "RSA-SHA256", Fingerprint = "f", Signer = "s", SignedAtUtc = DateTimeOffset.UtcNow, PublicKey = "k", Value = "v" };
        var record = new FurionPluginRecord
        {
            PluginId = "demo",
            Manifest = TestHelpers.Manifest("demo"),
            State = FurionPluginState.Enabled,
            InstallPath = "path",
            InstalledAtUtc = DateTimeOffset.UtcNow,
            Signature = signature
        };

        var stateChanged = record with { State = FurionPluginState.Disabled, Failure = null };
        var relocated = record with { InstallPath = "new-path" };

        await Assert.That(stateChanged.Signed).IsTrue();
        await Assert.That(stateChanged.Signature).IsSameReferenceAs(signature);
        await Assert.That(stateChanged.State).IsEqualTo(FurionPluginState.Disabled);
        await Assert.That(relocated.Signed).IsTrue();
        await Assert.That(relocated.Signature).IsSameReferenceAs(signature);
        await Assert.That(relocated.InstallPath).IsEqualTo("new-path");
        await Assert.That(record.InstallPath).IsEqualTo("path");
    }
}
