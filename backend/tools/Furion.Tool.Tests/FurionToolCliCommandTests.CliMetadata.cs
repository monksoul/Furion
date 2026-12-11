// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tool.Tests;

/// <summary>
/// 命令行帮助与版本输出契约测试
/// </summary>
/// <remarks>
/// help 后接子命令时打印该子命令用法，version 不带构建元数据。
/// </remarks>
public sealed partial class FurionToolCliCommandTests
{
    /// <summary>
    /// 验证 --version 输出去掉构建元数据的版本
    /// </summary>
    [Test]
    public async Task Version_OutputHasNoBuildMetadata()
    {
        var (exitCode, output) = await RunProgramCapturingOutputAsync(["--version"]);

        var text = output.Trim();
        await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success);
        await Assert.That(text).DoesNotContain("+")
            .Because("the version output must not leak the commit hash build metadata.");
        var core = text.Split('-')[0];
        var segments = core.Split('.');
        await Assert.That(segments.Length).IsEqualTo(3)
            .Because($"the version core must have major.minor.patch, but was '{text}'.");
        foreach (var segment in segments)
        {
            await Assert.That(int.TryParse(segment, out _)).IsTrue()
                .Because($"version segment '{segment}' must be numeric in '{text}'.");
        }
    }

    /// <summary>
    /// 验证 help 后接子命令时打印该子命令的用法
    /// </summary>
    [Test]
    public async Task Help_Subcommand_PrintsSubcommandUsage()
    {
        var (exitCode, output) = await RunProgramCapturingOutputAsync(["help", "pack"]);

        await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success);
        await Assert.That(output).Contains("Usage: furion pack")
            .Because("'furion help pack' must forward to the pack command help instead of the top-level usage.");
        await Assert.That(output).Contains("--source");
    }

    /// <summary>
    /// 验证 help 不带子命令时仍打印顶层用法
    /// </summary>
    [Test]
    public async Task Help_WithoutSubcommand_PrintsTopLevelUsage()
    {
        var (exitCode, output) = await RunProgramCapturingOutputAsync(["help"]);

        await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success);
        await Assert.That(output).Contains("Usage: furion <command>");
        await Assert.That(output).Contains("Commands:");
    }

    /// <summary>
    /// 运行命令行入口并捕获标准输出
    /// </summary>
    /// <param name="args">命令行参数</param>
    /// <returns>退出码与标准输出文本</returns>
    private static async Task<(int ExitCode, string Output)> RunProgramCapturingOutputAsync(string[] args)
    {
        var originalOut = Console.Out;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        try
        {
            var exitCode = await Program.Main(args);
            return (exitCode, writer.ToString());
        }
        finally
        {
            Console.SetOut(originalOut);
        }
    }
}
