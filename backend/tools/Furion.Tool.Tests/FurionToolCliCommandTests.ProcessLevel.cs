// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Diagnostics;
using System.Text.Json;

namespace Furion.Tool.Tests;

/// <summary>
/// 命令行真实进程级回归测试
/// </summary>
/// <remarks>
/// 通过 dotnet 启动 Furion.Tool.dll，覆盖帮助、JSON 信封与令牌不回显。
/// </remarks>
public sealed partial class FurionToolCliCommandTests
{
    /// <summary>
    /// 验证真实进程 --help 列出全部子命令
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Extended)]
    public async Task ProcessLevel_Help_ListsAllSubcommands(CancellationToken cancellationToken)
    {
        var (exitCode, stdout, _) = await RunToolProcessAsync(["--help"]);

        await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success);
        foreach (var command in new[] { "new", "pack", "schema", "diagnose", "install", "upgrade", "uninstall" })
        {
            await Assert.That(stdout).Contains(command);
        }
    }

    /// <summary>
    /// 验证真实进程的 JSON 失败信封是单行且可解析
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Extended)]
    public async Task ProcessLevel_JsonFailure_EmitsSingleLineEnvelope(CancellationToken cancellationToken)
    {
        var (exitCode, _, stderr) = await RunToolProcessAsync(["--json", "pack"]);

        await Assert.That(exitCode).IsEqualTo(CliExitCodes.UsageError);
        var line = stderr.TrimEnd('\r', '\n');
        await Assert.That(line).DoesNotContain("\n");
        using var document = JsonDocument.Parse(line);
        await Assert.That(document.RootElement.GetProperty("ok").GetBoolean()).IsFalse();
        await Assert.That(document.RootElement.GetProperty("error").GetProperty("code").GetString()).IsEqualTo(CliErrorCodes.Usage);
    }

    /// <summary>
    /// 验证真实进程错误输出不回显管理面令牌
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Extended)]
    public async Task ProcessLevel_ErrorOutput_DoesNotEchoToken(CancellationToken cancellationToken)
    {
        const string token = "process-level-secret-token";
        var (exitCode, stdout, stderr) = await RunToolProcessAsync(
            ["--json", "diagnose", "--http", "http://127.0.0.1:1", "--token", token]);

        await Assert.That(exitCode).IsNotEqualTo(CliExitCodes.Success);
        await Assert.That(stdout).DoesNotContain(token);
        await Assert.That(stderr).DoesNotContain(token);
    }

    /// <summary>
    /// 启动 Furion.Tool.dll 子进程并收集输出
    /// </summary>
    /// <param name="args">命令行参数</param>
    /// <returns>退出码、标准输出与标准错误</returns>
    private static async Task<(int ExitCode, string Stdout, string Stderr)> RunToolProcessAsync(string[] args)
    {
        var startInfo = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        startInfo.ArgumentList.Add(typeof(Program).Assembly.Location);
        foreach (var argument in args)
        {
            startInfo.ArgumentList.Add(argument);
        }

        startInfo.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
        using var process = Process.Start(startInfo)!;
        var stdoutTask = process.StandardOutput.ReadToEndAsync();
        var stderrTask = process.StandardError.ReadToEndAsync();
        await process.WaitForExitAsync();
        return (process.ExitCode, await stdoutTask, await stderrTask);
    }
}
