// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Diagnose;

namespace Furion.Tool.Tests;

/// <summary>
/// 诊断管理面残留的退出码测试
/// </summary>
/// <remarks>
/// 管理面报告待处理残留时必须返回 6。
/// </remarks>
public sealed partial class FurionToolCliCommandTests
{
    /// <summary>
    /// 验证管理面报告待重启残留时返回退出码 6
    /// </summary>
    [Test]
    public async Task Diagnose_ManagementWarnings_Exit6()
    {
        using var server = FakeServer.Start(200, """[{"pluginId":"demo","status":"restart-pending"}]""");

        var (exitCode, output) = await RunProgramCapturingOutputAsync(
            ["diagnose", "--http-only", "--http", server.BaseUrl]);

        await Assert.That(exitCode).IsEqualTo(CliExitCodes.DiagnosticsFound)
            .Because("management findings that need attention must map to the diagnostics-found exit code 6.");
        await Assert.That(output).Contains("demo")
            .Because("the report must name the plugin that needs attention.");
        await Assert.That(output).Contains("restart")
            .Because("the report must explain that a host restart clears the pending residue.");
    }

    /// <summary>
    /// 验证发现残留或无法下结论时诊断 JSON 不报告成功
    /// </summary>
    [Test]
    public async Task ResolveJsonOk_ResidueAndInconclusive_AreNotOk()
    {
        var clean = new FurionResidueFinding(FurionResidueVerdict.Clean, "dump.dmp", 0);
        var residue = new FurionResidueFinding(FurionResidueVerdict.LiveContexts, "dump.dmp", 1);
        var inconclusive = new FurionResidueFinding(FurionResidueVerdict.Inconclusive, "dump.dmp", 0,
            failureReason: "cannot verify");
        var failed = new FurionResidueFinding(FurionResidueVerdict.Failed, "dump.dmp", 0,
            failureReason: "analysis failed");

        await Assert.That(DiagnoseCommand.ResolveJsonOk(clean)).IsTrue();
        await Assert.That(DiagnoseCommand.ResolveJsonOk(residue)).IsFalse()
            .Because("residue findings must not be reported as ok:true");
        await Assert.That(DiagnoseCommand.ResolveJsonOk(inconclusive)).IsFalse();
        await Assert.That(DiagnoseCommand.ResolveJsonOk(failed)).IsFalse();
    }
}
