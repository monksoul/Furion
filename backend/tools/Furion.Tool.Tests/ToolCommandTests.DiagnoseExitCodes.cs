// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tool.Tests;

/// <summary>
/// 诊断管理面残留的退出码测试
/// </summary>
/// <remarks>
/// 管理面报告待处理残留时必须返回 6。
/// </remarks>
public sealed partial class ToolCommandTests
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
}
