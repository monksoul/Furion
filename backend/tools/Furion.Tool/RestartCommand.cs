// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Diagnose;

namespace Furion.Tool;

/// <summary>
/// restart 子命令处理器
/// </summary>
/// <remarks>
/// 请求运行中的宿主重启。
/// </remarks>
internal static class RestartCommand
{
    /// <summary>
    /// 执行 restart 子命令
    /// </summary>
    /// <param name="args">restart 之后的命令行参数</param>
    /// <returns>0 已发起重启，1 内部错误，2 参数错误，5 网络或 IO 失败，7 宿主拒绝，130 用户取消</returns>
    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length > 0 && args[0] is "-h" or "--help")
        {
            PrintUsage();
            return 0;
        }

        if (!TryParse(args, out var settings, out var error))
        {
            CliOutput.WriteFailure("restart", new CliFailure(CliErrorCodes.Usage, error, "Run 'furion restart --help' for the accepted options."));
            if (!CliAmbient.Globals.Json)
            {
                PrintUsage();
            }

            return CliExitCodes.UsageError;
        }

        await settings.Connection.WarnIfTokenFromCommandLineAsync();

        if (settings.DryRun)
        {
            var uri = ToolManagementClient.Resolve(settings.Connection.HttpBase!, FurionManagementDefaults.HostRestartPath);
            CliOutput.WriteHuman($"dry-run: POST {uri}");
            CliOutput.WriteSuccess("restart", new { dryRun = true, method = "POST", uri });
            return CliExitCodes.Success;
        }

        using var client = settings.Connection.CreateClient(TimeSpan.FromSeconds(settings.Connection.TimeoutSeconds));
        try
        {
            var response = await client.SendAsync(HttpMethod.Post, FurionManagementDefaults.HostRestartPath, null, null, CliAmbient.CancellationToken).ConfigureAwait(false);
            var body = response.Body;
            switch ((int)response.StatusCode)
            {
                case 202:
                    CliOutput.WriteHuman("Managed restart initiated; the host will launch a new instance and shut down. Unreclaimed plugin load contexts are released when the process exits.");
                    CliOutput.WriteSuccess("restart", new { restarted = true });
                    return CliExitCodes.Success;
                case 400 or 409 or 422:
                    CliOutput.WriteFailure("restart", new CliFailure(CliErrorCodes.ManagementRefused, $"The host refused the restart request with HTTP {(int)response.StatusCode}.", "Inspect the host logs for the attributed error code, then retry."));
                    return CliExitCodes.HostRejected;
                case 401 or 403:
                    CliOutput.WriteFailure("restart", new CliFailure(CliErrorCodes.ManagementUnauthorized, "The host rejected the restart request (not authorized).", "Pass --token <bearer> for a host.restart credential."));
                    return CliExitCodes.HostRejected;
                case 503:
                    CliOutput.WriteFailure("restart", new CliFailure(CliErrorCodes.ManagementRefused, $"The host could not launch a new instance: {body}", "Check that the host process can be started by itself and retry."));
                    return CliExitCodes.InternalError;
                case 404 or 405:
                    CliOutput.WriteFailure("restart", new CliFailure(CliErrorCodes.ManagementEndpointMissing, $"The host did not expose the restart management endpoint (HTTP {(int)response.StatusCode}).", "Pass --http <base-url> including the management mount prefix, for example " + FurionManagementDefaults.ExampleBaseUrl + ", and check that the host exposes the restart endpoint."));
                    return CliExitCodes.InternalError;
                default:
                    CliOutput.WriteFailure("restart", new CliFailure(CliErrorCodes.ManagementRefused, $"The host refused the restart request with HTTP {(int)response.StatusCode}.", "Inspect the host logs for the attributed error code, then retry."));
                    return CliExitCodes.InternalError;
            }
        }
        catch (OperationCanceledException)
        {
            if (CliAmbient.CancellationToken.IsCancellationRequested)
            {
                CliOutput.WriteFailure("restart", new CliFailure(CliErrorCodes.Canceled, "The command was canceled.", null));
                return CliExitCodes.Canceled;
            }

            CliOutput.WriteFailure("restart", new CliFailure(CliErrorCodes.ManagementTimeout, $"The restart request timed out after {settings.Connection.TimeoutSeconds} second(s).", "Raise --timeout or check host responsiveness."));
            return CliExitCodes.IOError;
        }
        catch (HttpRequestException exception)
        {
            CliOutput.WriteFailure("restart", new CliFailure(CliErrorCodes.ManagementUnreachable, "Failed to reach the host management endpoint: " + exception.Message, "Check --http and that the host is listening."));
            return CliExitCodes.IOError;
        }
    }

    /// <summary>
    /// 解析 restart 子命令参数
    /// </summary>
    /// <param name="args">restart 之后的命令行参数</param>
    /// <param name="settings">解析结果</param>
    /// <param name="error">错误提示</param>
    /// <returns>解析成功返回真，否则返回假</returns>
    private static bool TryParse(string[] args, out RestartSettings settings, out string error)
    {
        settings = new RestartSettings();
        for (var index = 0; index < args.Length; index++)
        {
            if (CliConnectionOptions.TryParseOption(args, ref index, settings.Connection, allowTimeout: true, out var connectionError))
            {
                if (connectionError is not null)
                {
                    error = connectionError;
                    return false;
                }

                continue;
            }

            switch (args[index])
            {
                case "--dry-run":
                    settings.DryRun = true;
                    break;
                default:
                    error = $"Unknown argument: {args[index]}";
                    return false;
            }
        }

        if (string.IsNullOrWhiteSpace(settings.Connection.HttpBase))
        {
            error = "Pass --http <base-url> of a running Furion host management surface.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    /// <summary>
    /// 打印 restart 子命令用法
    /// </summary>
    private static void PrintUsage()
    {
        Console.WriteLine("Usage: furion restart --http <base-url> [--token <bearer>] [--timeout <seconds>]");
        Console.WriteLine();
        Console.WriteLine("Options:");
        Console.WriteLine("      --http <base-url>   Running host management surface including the mount prefix, e.g. " + FurionManagementDefaults.ExampleBaseUrl + ".");
        Console.WriteLine("      --token <bearer>    Bearer token with the host.restart permission; prefer the FURION_TOKEN environment variable.");
        Console.WriteLine("      --timeout <seconds> HTTP request timeout, default is 10.");
        Console.WriteLine("      --dry-run          Print the management request without sending it.");
        Console.WriteLine("  -h, --help              Show this help.");
        Console.WriteLine();
        foreach (var line in CliExitCodes.DescribeAll())
        {
            Console.WriteLine(line);
        }
    }

    /// <summary>
    /// restart 子命令设置
    /// </summary>
    private sealed class RestartSettings
    {
        /// <summary>
        /// 管理面连接选项
        /// </summary>
        /// <remarks>
        /// 令牌默认取 <c>FURION_TOKEN</c>。
        /// </remarks>
        public CliConnectionOptions Connection { get; } = CliConnectionOptions.Create();

        /// <summary>
        /// 是否只打印请求不发送
        /// </summary>
        public bool DryRun { get; set; }
    }
}
