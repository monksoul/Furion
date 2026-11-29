// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 插件数据目录命名空间与待清理台账计数测试
/// </summary>
/// <remarks>
/// 大脑内部账本目录名不得作为插件标识，否则卸载会删掉共享账本。
/// 待清理失败次数必须落盘，重启后仍能继续累加。
/// </remarks>
public sealed class FurionDataIntegrityAuditTests
{
    /// <summary>
    /// 验证与大脑数据目录内部目录同名的插件标识被拒绝
    /// </summary>
    /// <param name="pluginId">与内部目录同名的插件标识</param>
    [Test]
    [Arguments("records")]
    [Arguments("licenses")]
    [Arguments("trust")]
    [Arguments("integrity")]
    public async Task Parse_ReservedDataDirectoryId_IsRejected(string pluginId)
    {
        var json = $$"""
            { "id": "{{pluginId}}", "name": "demo", "version": "1.0.0", "entry": "Demo.dll" }
            """;

        var exception = (await Assert.That(() => FurionPluginManifestParser.Parse(json))
            .ThrowsExactly<FurionPluginPackageException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.package.invalid_manifest");
        var details = string.Join(" ", (exception.Details as IReadOnlyList<string>) ?? []);
        await Assert.That(details).Contains("reserved");
    }

    /// <summary>
    /// 验证带连字符的相近标识仍被接受
    /// </summary>
    [Test]
    public async Task Parse_SimilarDataDirectoryId_IsAccepted()
    {
        var manifest = FurionPluginManifestParser.Parse("""
            { "id": "record-store", "name": "demo", "version": "1.0.0", "entry": "Demo.dll" }
            """);

        await Assert.That(manifest.Id).IsEqualTo("record-store");
    }

    /// <summary>
    /// 验证待清理失败次数在重复调用中累加并落盘
    /// </summary>
    [Test]
    public async Task RecordCleanupFailure_PersistsAttemptsAcrossCalls()
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var ledger = CreateLedger(directory);
            ledger.RegisterCleanup("demo", removeData: true, removeRecord: true);

            var first = ledger.RecordCleanupFailure("demo");
            var second = ledger.RecordCleanupFailure("demo");

            await Assert.That(first).IsEqualTo(1);
            await Assert.That(second).IsEqualTo(2)
                .Because("each failure must persist so a restart continues from the stored count.");

            var reopened = CreateLedger(directory);
            var third = reopened.RecordCleanupFailure("demo");

            await Assert.That(third).IsEqualTo(3)
                .Because("a reopened ledger must continue from the persisted failure count.");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 在指定内容根下创建待清理台账
    /// </summary>
    /// <param name="contentRoot">内容根目录</param>
    /// <returns>待清理台账</returns>
    private static FurionPendingLedger CreateLedger(string contentRoot) =>
        new(new FurionOptions(), new TestHelpers.FakeEnvironment(contentRoot), NullLogger<FurionPendingLedger>.Instance);
}
