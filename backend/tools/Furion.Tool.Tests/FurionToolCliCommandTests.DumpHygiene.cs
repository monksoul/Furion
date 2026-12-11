// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Reflection;

namespace Furion.Tool.Tests;

/// <summary>
/// 诊断转储保留提示测试
/// </summary>
/// <remarks>
/// 保留转储时必须提示敏感内容并给出可粘贴的清理命令。
/// </remarks>
public sealed partial class FurionToolCliCommandTests
{
    /// <summary>
    /// 验证保留转储时输出敏感内容警告与清理命令
    /// </summary>
    [Test]
    public async Task Diagnose_RetainedDump_PrintsCredentialWarningAndCleanupCommand()
    {
        CliAmbient.Globals = new CliGlobals(false, CliVerbosity.Normal, false);
        var dumpPath = Path.Combine(Path.GetTempPath(), "furion-retained-" + Guid.NewGuid().ToString("N") + ".dmp");
        var writer = new StringWriter();
        var originalOut = Console.Out;
        Console.SetOut(writer);
        try
        {
            var method = typeof(DiagnoseCommand).GetMethod("WriteDumpRetained", BindingFlags.NonPublic | BindingFlags.Static)!;
            method.Invoke(null, [dumpPath]);
        }
        finally
        {
            Console.SetOut(originalOut);
        }

        var output = writer.ToString();
        await Assert.That(output).Contains("may contain credentials");
        await Assert.That(output).Contains("cleanup: ");
        var expectedCommand = OperatingSystem.IsWindows()
            ? "Remove-Item -LiteralPath '" + dumpPath + "' -Force"
            : "rm -f -- '" + dumpPath + "'";
        await Assert.That(output).Contains(expectedCommand);
    }

    /// <summary>
    /// 验证清理命令按平台生成且包含完整转储路径
    /// </summary>
    [Test]
    public async Task DiagnoseDumpHint_BuildsPlatformCommand()
    {
        var dumpPath = Path.Combine(Path.GetTempPath(), "furion-hint-probe.dmp");
        var command = FurionDiagnoseDumpHint.BuildCleanupCommand(dumpPath);

        await Assert.That(command).Contains(dumpPath);
        await Assert.That(OperatingSystem.IsWindows() ? command.StartsWith("Remove-Item ", StringComparison.Ordinal) : command.StartsWith("rm -f -- ", StringComparison.Ordinal)).IsTrue();
        await Assert.That(FurionDiagnoseDumpHint.CredentialWarning).Contains("credentials");
    }
}
