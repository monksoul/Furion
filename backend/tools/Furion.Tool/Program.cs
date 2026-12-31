// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Reflection;

namespace Furion.Tool;

/// <summary>
/// furion 命令行入口
/// </summary>
/// <remarks>
/// 打包插件、生成插件项目、诊断卸载残留、管理宿主插件。
/// </remarks>
public static class Program
{
    /// <summary>
    /// 命令入口
    /// </summary>
    /// <remarks>
    /// 未预料到的异常也转成退出码和错误信息，<c>--json</c> 时按 JSON 输出。
    /// </remarks>
    /// <param name="args">命令行参数</param>
    /// <returns>进程退出码，取值见顶层用法里的退出码表</returns>
    public static async Task<int> Main(string[] args)
    {
        args = CliArguments.ExpandEqualsForm(args);
        if (args.Length == 0)
        {
            PrintUsage();
            return CliExitCodes.Success;
        }

        var withoutGlobals = CliOutput.SplitGlobals(args, out var globals, out var globalsError);
        CliAmbient.Globals = globals;
        if (globalsError is not null)
        {
            CliOutput.WriteFailure("cli", new CliFailure(CliErrorCodes.Usage, globalsError, "Run 'furion --help' for the accepted global options."));
            return CliExitCodes.UsageError;
        }

        if (withoutGlobals.Length > 0 && withoutGlobals[0] is "--version" or "-v")
        {
            if (CliAmbient.Globals.Json)
            {
                CliOutput.WriteSuccess("version", new { version = GetVersion() });
            }
            else
            {
                CliOutput.WriteResult(GetVersion());
            }

            return CliExitCodes.Success;
        }

        if (withoutGlobals.Length >= 2 && withoutGlobals[0] == "help")
        {
            withoutGlobals = [withoutGlobals[1], "--help"];
        }

        if (withoutGlobals.Length == 0 || withoutGlobals[0] is "-h" or "--help" or "help")
        {
            PrintUsage();
            return CliExitCodes.Success;
        }

        var subcommand = withoutGlobals[0];
        var rest = withoutGlobals.Length > 1 ? withoutGlobals[1..] : [];
        if (rest.Any(static argument => argument is "-h" or "--help"))
        {
            rest = ["--help"];
        }
        using var cancellation = new CancellationTokenSource();
        var cancelRequests = 0;
        ConsoleCancelEventHandler cancelHandler = (_, eventArgs) =>
        {
            cancelRequests++;
            eventArgs.Cancel = cancelRequests < 2;
            cancellation.Cancel();
        };
        Console.CancelKeyPress += cancelHandler;
        CliAmbient.CancellationToken = cancellation.Token;
        try
        {
            return subcommand switch
            {
                "pack" => await PackCommand.RunAsync(rest).ConfigureAwait(false),
                "schema" => await PackCommand.RunSchemaAsync(rest).ConfigureAwait(false),
                "diagnose" or "diag" => await DiagnoseCommand.RunAsync(rest).ConfigureAwait(false),
                "restart" => await RestartCommand.RunAsync(rest).ConfigureAwait(false),
                "bootstrap" => await BootstrapCommand.RunAsync(rest).ConfigureAwait(false),
                "new" => await NewCommand.RunAsync(rest).ConfigureAwait(false),
                "install" => await PluginCommand.RunInstallAsync(rest).ConfigureAwait(false),
                "upgrade" => await PluginCommand.RunUpgradeAsync(rest).ConfigureAwait(false),
                "uninstall" => await PluginCommand.RunUninstallAsync(rest).ConfigureAwait(false),
                "enable" => await PluginCommand.RunEnableAsync(rest).ConfigureAwait(false),
                "disable" => await PluginCommand.RunDisableAsync(rest).ConfigureAwait(false),
                "reload" => await PluginCommand.RunReloadAsync(rest).ConfigureAwait(false),
                _ => ReportUnknown(subcommand)
            };
        }
        catch (OperationCanceledException)
        {
            CliOutput.WriteFailure(subcommand, new CliFailure(CliErrorCodes.Canceled, "The command was canceled.", null));
            return CliExitCodes.Canceled;
        }
        catch (UnauthorizedAccessException exception)
        {
            CliOutput.WriteFailure(subcommand, new CliFailure(CliErrorCodes.AccessDenied, $"Access denied: {exception.Message}", "Run the command with an account that can access the target path."));
            return CliExitCodes.IOError;
        }
        catch (IOException exception)
        {
            CliOutput.WriteFailure(subcommand, new CliFailure(CliErrorCodes.IoFailure, $"File or IO failure: {exception.Message}", "Check that the path exists, is readable, and is not locked by another process."));
            return CliExitCodes.IOError;
        }
        catch (Exception exception)
        {
            CliOutput.WriteFailure(subcommand, new CliFailure(CliErrorCodes.InternalFailure, $"Unexpected tool failure: {exception.Message}", null));
            return CliExitCodes.InternalError;
        }
        finally
        {
            Console.CancelKeyPress -= cancelHandler;
            CliAmbient.CancellationToken = CancellationToken.None;
        }
    }

    /// <summary>
    /// 报告未知子命令错误
    /// </summary>
    /// <remarks>
    /// 非 JSON 输出时一并打印顶层用法。
    /// </remarks>
    /// <param name="subcommand">未识别的子命令</param>
    /// <returns>固定返回 2</returns>
    private static int ReportUnknown(string subcommand)
    {
        var suggestion = ClosestCommand(subcommand);
        var message = suggestion is null
            ? $"Unknown command: {subcommand}"
            : $"Unknown command: {subcommand}. Did you mean '{suggestion}'?";
        CliOutput.WriteFailure(subcommand, new CliFailure(CliErrorCodes.Usage, message, "Run 'furion --help' for the command list."));
        if (!CliAmbient.Globals.Json)
        {
            Console.WriteLine();
            PrintUsage();
        }

        return CliExitCodes.UsageError;
    }

    /// <summary>
    /// 读取当前工具版本
    /// </summary>
    /// <remarks>
    /// 取不到信息版本时回退程序集版本。
    /// </remarks>
    /// <returns>版本号，不含构建元数据</returns>
    private static string GetVersion()
    {
        var assembly = typeof(Program).Assembly;
        var informational = assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
        if (string.IsNullOrWhiteSpace(informational))
        {
            return assembly.GetName().Version?.ToString() ?? "0.0.0";
        }

        var metadata = informational.IndexOf('+', StringComparison.Ordinal);
        return metadata < 0 ? informational : informational[..metadata];
    }

    /// <summary>
    /// 在已知子命令里找编辑距离最近的候选
    /// </summary>
    /// <param name="input">用户输入的子命令</param>
    /// <returns>最近候选，编辑距离超过 2 时为空</returns>
    private static string? ClosestCommand(string input)
    {
        string? best = null;
        var bestDistance = int.MaxValue;
        foreach (var command in CliCommands.Names)
        {
            var distance = EditDistance(input, command);
            if (distance < bestDistance)
            {
                best = command;
                bestDistance = distance;
            }
        }

        return bestDistance <= 2 ? best : null;
    }

    /// <summary>
    /// 计算两个文本的编辑距离
    /// </summary>
    /// <param name="left">左侧文本</param>
    /// <param name="right">右侧文本</param>
    /// <returns>莱文斯坦距离</returns>
    private static int EditDistance(string left, string right)
    {
        var previous = new int[right.Length + 1];
        var current = new int[right.Length + 1];
        for (var column = 0; column <= right.Length; column++)
        {
            previous[column] = column;
        }

        for (var row = 1; row <= left.Length; row++)
        {
            current[0] = row;
            for (var column = 1; column <= right.Length; column++)
            {
                var cost = char.ToLowerInvariant(left[row - 1]) == char.ToLowerInvariant(right[column - 1]) ? 0 : 1;
                current[column] = Math.Min(Math.Min(current[column - 1] + 1, previous[column] + 1), previous[column - 1] + cost);
            }

            (previous, current) = (current, previous);
        }

        return previous[right.Length];
    }

    /// <summary>
    /// 打印顶层用法
    /// </summary>
    private static void PrintUsage()
    {
        Console.WriteLine("Usage: furion <command> [options]");
        Console.WriteLine();
        Console.WriteLine("Commands:");
        foreach (var command in CliCommands.All)
        {
            Console.WriteLine($"  {command.Name,-11}{command.Description}");
        }

        Console.WriteLine();
        Console.WriteLine("Global options (accepted at any position, e.g. 'furion --json pack ...'):");
        Console.WriteLine("      --json                    Emit machine-readable JSON objects on stdout/stderr.");
        Console.WriteLine("      --verbosity <level>       quiet | normal (default).");
        Console.WriteLine("      -v, --version             Print the tool version and exit.");
        Console.WriteLine();
        foreach (var line in CliExitCodes.DescribeAll())
        {
            Console.WriteLine(line);
        }
        Console.WriteLine();
        Console.WriteLine("Run 'furion <command> --help' for subcommand options.");
    }
}
