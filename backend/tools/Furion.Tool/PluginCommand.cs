// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Diagnose;
using System.Net;
using System.Net.Http.Headers;

namespace Furion.Tool;

/// <summary>
/// 插件管理子命令处理器
/// </summary>
/// <remarks>
/// 向运行中宿主的插件管理面发送安装、升级、卸载、启用、禁用与重载请求。
/// </remarks>
internal static class PluginCommand
{
    /// <summary>
    /// 客户端单次上传字节上界，512 MiB
    /// </summary>
    /// <remarks>
    /// 客户端上限不跟随宿主配置。
    /// 宿主上限取配置 <c>Furion:PluginHost:MaxPackageSizeBytes</c>。
    /// 宿主上限默认 100 MiB。
    /// </remarks>
    private const long MaxUploadBytes = 512L * 1024 * 1024;

    /// <summary>
    /// 子命令成员定义
    /// </summary>
    private static readonly Member[] s_members =
    [
        new("install", HttpMethod.Post, ".fpkg", "Install a .fpkg package into the running host.", static (settings, value) => settings.PackagePath = value),
        new("upgrade", HttpMethod.Post, ".fpkg", "Upgrade an installed plugin from a .fpkg package in the running host.", static (settings, value) => settings.PackagePath = value),
        new("uninstall", HttpMethod.Delete, "id", "Uninstall a plugin from the running host.", static (settings, value) => settings.PluginId = value),
        new("enable", HttpMethod.Post, "id", "Enable an installed plugin in the running host.", static (settings, value) => settings.PluginId = value),
        new("disable", HttpMethod.Post, "id", "Disable an installed plugin in the running host.", static (settings, value) => settings.PluginId = value),
        new("reload", HttpMethod.Post, "id", "Reload an enabled plugin in the running host.", static (settings, value) => settings.PluginId = value)
    ];

    /// <summary>
    /// 执行 install 子命令
    /// </summary>
    /// <param name="args">install 之后的命令行参数</param>
    /// <returns>进程退出码，取值见顶层用法里的退出码表</returns>
    public static Task<int> RunInstallAsync(string[] args) => RunAsync("install", args);

    /// <summary>
    /// 执行 upgrade 子命令
    /// </summary>
    /// <param name="args">upgrade 之后的命令行参数</param>
    /// <returns>进程退出码，取值见顶层用法里的退出码表</returns>
    public static Task<int> RunUpgradeAsync(string[] args) => RunAsync("upgrade", args);

    /// <summary>
    /// 执行 uninstall 子命令
    /// </summary>
    /// <param name="args">uninstall 之后的命令行参数</param>
    /// <returns>进程退出码，取值见顶层用法里的退出码表</returns>
    public static Task<int> RunUninstallAsync(string[] args) => RunAsync("uninstall", args);

    /// <summary>
    /// 执行 enable 子命令
    /// </summary>
    /// <param name="args">enable 之后的命令行参数</param>
    /// <returns>进程退出码，取值见顶层用法里的退出码表</returns>
    public static Task<int> RunEnableAsync(string[] args) => RunAsync("enable", args);

    /// <summary>
    /// 执行 disable 子命令
    /// </summary>
    /// <param name="args">disable 之后的命令行参数</param>
    /// <returns>进程退出码，取值见顶层用法里的退出码表</returns>
    public static Task<int> RunDisableAsync(string[] args) => RunAsync("disable", args);

    /// <summary>
    /// 执行 reload 子命令
    /// </summary>
    /// <param name="args">reload 之后的命令行参数</param>
    /// <returns>进程退出码，取值见顶层用法里的退出码表</returns>
    public static Task<int> RunReloadAsync(string[] args) => RunAsync("reload", args);

    /// <summary>
    /// 按子命令解析参数并发送管理面请求
    /// </summary>
    /// <remarks>
    /// 包超过客户端上限时按用法错误退出，不发送请求。
    /// </remarks>
    /// <param name="subcommand">子命令名</param>
    /// <param name="args">子命令之后的命令行参数</param>
    /// <returns>进程退出码，取值见顶层用法里的退出码表</returns>
    private static async Task<int> RunAsync(string subcommand, string[] args)
    {
        var member = FindMember(subcommand);
        if (args.Length > 0 && args[0] is "-h" or "--help")
        {
            PrintUsage(member);
            return 0;
        }

        if (!TryParse(member, args, out var settings, out var error))
        {
            CliOutput.WriteFailure(subcommand, new CliFailure(CliErrorCodes.Usage, error, $"Run 'furion {subcommand} --help' for the accepted options."));
            if (!CliAmbient.Globals.Json)
            {
                PrintUsage(member);
            }

            return CliExitCodes.UsageError;
        }

        await settings.Connection.WarnIfTokenFromCommandLineAsync();

        if (string.IsNullOrWhiteSpace(settings.Connection.HttpBase))
        {
            CliOutput.WriteFailure(subcommand, new CliFailure(CliErrorCodes.Usage, "The host management base URL is required.", "Pass --http <base-url> of a running Furion host management surface."));
            if (!CliAmbient.Globals.Json)
            {
                PrintUsage(member);
            }

            return CliExitCodes.UsageError;
        }

        var requestPath = BuildRequestPath(member, settings);
        if (settings.DryRun)
        {
            var uri = ToolManagementClient.Resolve(settings.Connection.HttpBase, requestPath);
            CliOutput.WriteHuman($"dry-run: {member.Method} {uri}");
            CliOutput.WriteSuccess(subcommand, new { dryRun = true, method = member.Method.Method, uri, package = settings.PackagePath, pluginId = settings.PluginId });
            return CliExitCodes.Success;
        }

        long uploadBytes = 0;
        HttpContent? content = null;
        FileStream? packageStream = null;
        StreamContent? streamContent = null;
        using var client = settings.Connection.CreateClient();
        if (member.PositionalLabel == ".fpkg")
        {
            var packagePath = settings.PackagePath!;
            if (Directory.Exists(packagePath))
            {
                CliOutput.WriteFailure(subcommand, new CliFailure(CliErrorCodes.PackageUnreadable, $"The package path is a directory, not a .fpkg file: {packagePath}", "Pass the .fpkg package file path as the positional argument."));
                return CliExitCodes.UsageError;
            }

            try
            {
                packageStream = new FileStream(packagePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous | FileOptions.SequentialScan);
            }
            catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
            {
                CliOutput.WriteFailure(subcommand, new CliFailure(CliErrorCodes.PackageNotFound, $"Package file not found: {packagePath}", "Check the .fpkg path passed as the positional argument."));
                return CliExitCodes.IOError;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                CliOutput.WriteFailure(subcommand, new CliFailure(CliErrorCodes.PackageUnreadable, "Failed to read the package file: " + exception.Message, "Close any process holding the file and check read permissions."));
                return CliExitCodes.IOError;
            }

            uploadBytes = packageStream.Length;
            if (uploadBytes > MaxUploadBytes)
            {
                await packageStream.DisposeAsync();
                CliOutput.WriteFailure(subcommand, new CliFailure(CliErrorCodes.PackageTooLarge, $"Package file exceeds the client upload ceiling of {MaxUploadBytes / (1024 * 1024)} MiB (accident guard, not the host limit).", "The host default limit is 100 MiB (Furion:PluginHost:MaxPackageSizeBytes); raise it for large packages such as Next.js standalone. The client ceiling is independent of the host limit."));
                return CliExitCodes.UsageError;
            }

            streamContent = new StreamContent(packageStream);
            streamContent.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            streamContent.Headers.ContentLength = uploadBytes;
            content = streamContent;
        }

        var timeout = ResolveTimeout(settings.Connection.TimeoutSeconds, uploadBytes);
        try
        {
            var response = await client.SendAsync(member.Method, requestPath, content, timeout, CliAmbient.CancellationToken).ConfigureAwait(false);
            if (response.IsSuccessStatusCode)
            {
                var chain = ToolManagementClient.ReadPluginChain(response.Body);
                PrintChain(chain);
                CliOutput.WriteSuccess(subcommand, new { plugins = chain });
                return CliExitCodes.Success;
            }

            var hostCode = ToolManagementClient.ReadHostErrorCode(response.Body)
                ?? (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden
                    ? CliErrorCodes.ManagementUnauthorized
                    : CliErrorCodes.ManagementRefused);
            var hostDetails = ToolManagementClient.ReadHostErrorDetails(response.Body);
            if (response.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
            {
                CliOutput.WriteFailure(subcommand, new CliFailure(hostCode, $"The host rejected the {subcommand} request (not authorized).", "Pass --token <bearer> for a plugins.manage credential.",
                    Detail: hostDetails.Detail, TraceId: hostDetails.TraceId, State: hostDetails.State, Details: hostDetails.Details));
                return CliExitCodes.HostRejected;
            }

            if (response.StatusCode is HttpStatusCode.BadRequest or HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity)
            {
                var (remediation, command) = ResolveHostRejectionRemediation(hostCode, subcommand);
                CliOutput.WriteFailure(subcommand, new CliFailure(hostCode,
                    $"The host refused the {subcommand} request with HTTP {(int)response.StatusCode}.",
                    remediation, command,
                    Detail: hostDetails.Detail, TraceId: hostDetails.TraceId, State: hostDetails.State, Details: hostDetails.Details));
                return CliExitCodes.HostRejected;
            }

            if (response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.MethodNotAllowed)
            {
                CliOutput.WriteFailure(subcommand, new CliFailure(CliErrorCodes.ManagementEndpointMissing, $"The host did not expose the {subcommand} management endpoint (HTTP {(int)response.StatusCode}).", "Pass --http <base-url> including the management mount prefix, for example " + FurionManagementDefaults.ExampleBaseUrl + ", and check that the management console plugin is installed and enabled.",
                    Detail: hostDetails.Detail, TraceId: hostDetails.TraceId, State: hostDetails.State, Details: hostDetails.Details));
                return CliExitCodes.InternalError;
            }

            CliOutput.WriteFailure(subcommand, new CliFailure(hostCode, $"The host refused the {subcommand} request with HTTP {(int)response.StatusCode}.", "Inspect the host logs for the attributed error code, then retry."));
            return CliExitCodes.InternalError;
        }
        catch (OperationCanceledException)
        {
            if (CliAmbient.CancellationToken.IsCancellationRequested)
            {
                CliOutput.WriteFailure(subcommand, new CliFailure(CliErrorCodes.Canceled, "The command was canceled.", null));
                return CliExitCodes.Canceled;
            }

            CliOutput.WriteFailure(subcommand, new CliFailure(CliErrorCodes.ManagementTimeout, $"The {subcommand} request timed out after {timeout.TotalSeconds:n0} second(s).", "Raise --timeout or check host responsiveness."));
            return CliExitCodes.IOError;
        }
        catch (HttpRequestException exception)
        {
            CliOutput.WriteFailure(subcommand, new CliFailure(CliErrorCodes.ManagementUnreachable, "Failed to reach the host management endpoint at " + settings.Connection.HttpBase + ": " + exception.Message, "Check --http (for example --http " + FurionManagementDefaults.ExampleBaseUrl + ") and that the host is listening on that port."));
            return CliExitCodes.IOError;
        }
        finally
        {
            streamContent?.Dispose();
            if (packageStream is not null)
            {
                await packageStream.DisposeAsync();
            }
        }
    }

    /// <summary>
    /// 计算本次请求的整体超时
    /// </summary>
    /// <remarks>
    /// 上传请求在配置秒数之外按包大小追加传输时间。
    /// </remarks>
    /// <param name="timeoutSeconds">配置的超时秒数</param>
    /// <param name="uploadBytes">上传字节数，非上传请求为零</param>
    /// <returns>本次请求的整体超时</returns>
    private static TimeSpan ResolveTimeout(int timeoutSeconds, long uploadBytes)
    {
        var configured = TimeSpan.FromSeconds(timeoutSeconds);
        if (uploadBytes <= 0)
        {
            return configured;
        }

        var transferSeconds = Math.Ceiling(uploadBytes / (1024.0 * 1024.0));
        return configured + TimeSpan.FromSeconds(transferSeconds + 60);
    }

    /// <summary>
    /// 构造管理面请求相对路径
    /// </summary>
    /// <param name="member">子命令成员定义</param>
    /// <param name="settings">解析结果</param>
    /// <returns>以斜杠开头的端点相对路径</returns>
    /// <exception cref="InvalidOperationException">子命令没有对应的管理面端点时抛出</exception>
    private static string BuildRequestPath(Member member, PluginSettings settings)
    {
        return member.Name switch
        {
            "install" => $"/plugins?approve={FormatBoolean(settings.Approve)}&allowUnsigned={FormatBoolean(settings.AllowUnsigned)}&overrideReservedIdentity={FormatBoolean(settings.OverrideReservedIdentity)}&confirmSystem={FormatBoolean(settings.ConfirmSystem)}",
            "upgrade" => $"/plugins/upgrade?approve={FormatBoolean(settings.Approve)}&allowDowngrade={FormatBoolean(settings.AllowDowngrade)}&allowUnsigned={FormatBoolean(settings.AllowUnsigned)}&overrideReservedIdentity={FormatBoolean(settings.OverrideReservedIdentity)}&confirmSystem={FormatBoolean(settings.ConfirmSystem)}",
            "uninstall" => $"/plugins/{Uri.EscapeDataString(settings.PluginId!)}?confirmSystem={FormatBoolean(settings.ConfirmSystem)}&removeData={FormatBoolean(settings.RemoveData)}",
            "disable" => $"/plugins/{Uri.EscapeDataString(settings.PluginId!)}/disable?confirmSystem={FormatBoolean(settings.ConfirmSystem)}",
            "reload" => $"/plugins/{Uri.EscapeDataString(settings.PluginId!)}/reload?confirmSystem={FormatBoolean(settings.ConfirmSystem)}",
            "enable" => $"/plugins/{Uri.EscapeDataString(settings.PluginId!)}/enable",
            _ => throw new InvalidOperationException($"Subcommand '{member.Name}' has no management endpoint.")
        };
    }

    /// <summary>
    /// 把布尔值转成查询串文本
    /// </summary>
    /// <param name="value">布尔值</param>
    /// <returns>小写布尔文本</returns>
    private static string FormatBoolean(bool value) => value ? "true" : "false";

    /// <summary>
    /// 按宿主拒绝码给出修复建议
    /// </summary>
    /// <remarks>
    /// 修复建议为英文一句话，有可执行命令时一并给出。
    /// </remarks>
    /// <param name="code">宿主返回的错误码</param>
    /// <param name="subcommand">当前插件子命令</param>
    /// <returns>修复建议与可执行命令，无命令时为空</returns>
    internal static (string Remediation, string? Command) ResolveHostRejectionRemediation(string? code, string subcommand) => code switch
    {
        FurionDefaults.PluginDowngradeDeniedCode => ("Pass --allow-downgrade to accept the lower version explicitly.", $"furion {subcommand} --http <management-base> --allow-downgrade <package.fpkg>"),
        FurionDefaults.PluginTrustUnsignedCode => ("Pass --allow-unsigned to accept this unsigned package once, or sign it with the author key.", $"furion {subcommand} --http <management-base> --allow-unsigned <package.fpkg>"),
        FurionDefaults.PluginIdReservedCode => ("Pass --override-reserved-identity only when the reserved identity really belongs to this package.", $"furion {subcommand} --http <management-base> --override-reserved-identity <package.fpkg>"),
        FurionDefaults.PluginSystemProtectedCode => ("Pass --confirm-system only after confirming the system plugin may be changed.", PluginSystemProtectedCommand(subcommand)),
        _ => ("Inspect the host logs for the attributed error code, then retry.", null)
    };

    /// <summary>
    /// 生成系统插件拒绝时的修复命令
    /// </summary>
    /// <remarks>
    /// 安装与升级带包路径参数，其余子命令带插件标识。
    /// </remarks>
    /// <param name="subcommand">当前插件子命令</param>
    /// <returns>可执行的修复命令</returns>
    private static string PluginSystemProtectedCommand(string subcommand) => subcommand switch
    {
        "install" or "upgrade" => $"furion {subcommand} --http <management-base> --confirm-system <package.fpkg>",
        "uninstall" or "enable" or "disable" or "reload" => $"furion {subcommand} --http <management-base> --confirm-system <plugin-id>",
        _ => $"furion {subcommand} --http <management-base>"
    };

    /// <summary>
    /// 把插件链打印到标准输出
    /// </summary>
    /// <param name="chain">插件标识清单</param>
    private static void PrintChain(IReadOnlyList<string> chain)
    {
        CliOutput.WriteResult(chain.Count == 0 ? "Done." : "Plugins: " + string.Join(", ", chain));
    }

    /// <summary>
    /// 解析子命令参数
    /// </summary>
    /// <param name="member">子命令成员定义</param>
    /// <param name="args">子命令之后的命令行参数</param>
    /// <param name="settings">解析结果</param>
    /// <param name="error">错误提示</param>
    /// <returns>解析成功返回真，否则返回假</returns>
    private static bool TryParse(Member member, string[] args, out PluginSettings settings, out string error)
    {
        settings = new PluginSettings();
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
                case "--approve":
                    if (!member.SupportsApprove)
                    {
                        error = "Unknown argument: --approve";
                        return false;
                    }

                    settings.Approve = true;
                    break;
                case "--allow-downgrade":
                    if (!member.SupportsAllowDowngrade)
                    {
                        error = "Unknown argument: --allow-downgrade";
                        return false;
                    }

                    settings.AllowDowngrade = true;
                    break;
                case "--confirm-system":
                    if (!member.SupportsConfirmSystem)
                    {
                        error = "Unknown argument: --confirm-system";
                        return false;
                    }

                    settings.ConfirmSystem = true;
                    break;
                case "--remove-data":
                    if (!member.SupportsRemoveData)
                    {
                        error = "Unknown argument: --remove-data";
                        return false;
                    }

                    settings.RemoveData = true;
                    break;
                case "--allow-unsigned":
                    if (!member.SupportsAllowUnsigned)
                    {
                        error = "Unknown argument: --allow-unsigned";
                        return false;
                    }

                    settings.AllowUnsigned = true;
                    break;
                case "--override-reserved-identity":
                    if (!member.SupportsOverrideReservedIdentity)
                    {
                        error = "Unknown argument: --override-reserved-identity";
                        return false;
                    }

                    settings.OverrideReservedIdentity = true;
                    break;
                default:
                    if (args[index].StartsWith('-'))
                    {
                        error = $"Unknown argument: {args[index]}";
                        return false;
                    }

                    if (member.PositionalLabel == ".fpkg" && settings.PackagePath is not null)
                    {
                        error = "Only one .fpkg path may be passed.";
                        return false;
                    }

                    if (member.PositionalLabel == "id" && settings.PluginId is not null)
                    {
                        error = "Only one plugin id may be passed.";
                        return false;
                    }

                    member.Apply(settings, args[index]);
                    break;
            }
        }

        if (member.PositionalLabel == ".fpkg" && string.IsNullOrWhiteSpace(settings.PackagePath))
        {
            error = $"A .fpkg package path is required: furion {member.Name} <plugin.fpkg> --http <base-url>.";
            return false;
        }

        if (member.PositionalLabel == "id" && string.IsNullOrWhiteSpace(settings.PluginId))
        {
            error = $"A plugin id is required: furion {member.Name} <plugin-id> --http <base-url>.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    /// <summary>
    /// 按名字查找子命令成员定义
    /// </summary>
    /// <param name="subcommand">子命令名</param>
    /// <returns>成员定义</returns>
    private static Member FindMember(string subcommand) => Array.Find(s_members, member => member.Name == subcommand)!;

    /// <summary>
    /// 打印子命令用法
    /// </summary>
    /// <param name="member">子命令成员定义</param>
    private static void PrintUsage(Member member)
    {
        Console.WriteLine($"Usage: furion {member.Name} <{member.PositionalLabel}> --http <base-url> [--token <bearer>] [--timeout <seconds>]{member.ExtraOptions}");
        Console.WriteLine();
        Console.WriteLine(member.Description);
        Console.WriteLine();
        Console.WriteLine("Options:");
        Console.WriteLine($"      <{member.PositionalLabel}>".PadRight(27) + member.PositionalHelp);
        Console.WriteLine("      --http <base-url>   Running host management surface including the mount prefix, e.g. " + FurionManagementDefaults.ExampleBaseUrl + ".");
        Console.WriteLine("      --token <bearer>    Bearer token with the plugins.manage permission; prefer the FURION_TOKEN environment variable.");
        Console.WriteLine("      --timeout <seconds> HTTP request timeout, default is 10.");
        Console.WriteLine("      --dry-run          Print the management request without sending it.");
        if (member.SupportsApprove)
        {
            Console.WriteLine("      --approve           Approve an untrusted author and retry the install or upgrade.");
        }

        if (member.SupportsAllowDowngrade)
        {
            Console.WriteLine("      --allow-downgrade   Allow upgrading to a lower version.");
        }

        if (member.SupportsConfirmSystem)
        {
            Console.WriteLine("      --confirm-system    Explicitly allow the operation on a system plugin.");
        }

        if (member.SupportsRemoveData)
        {
            Console.WriteLine("      --remove-data       Also delete the plugin data directory; without it the data is kept.");
        }

        if (member.SupportsAllowUnsigned)
        {
            Console.WriteLine("      --allow-unsigned    Accept an unsigned package for this operation only.");
        }

        if (member.SupportsOverrideReservedIdentity)
        {
            Console.WriteLine("      --override-reserved-identity  Force a reserved identity conflict for this operation only.");
        }

        Console.WriteLine("  -h, --help              Show this help.");
        Console.WriteLine();
        foreach (var line in CliExitCodes.DescribeAll())
        {
            Console.WriteLine(line);
        }
    }

    /// <summary>
    /// 一条插件管理子命令的定义
    /// </summary>
    /// <param name="Name">子命令名</param>
    /// <param name="Method">管理面 HTTP 方法</param>
    /// <param name="PositionalLabel">位置参数标签</param>
    /// <param name="Description">子命令说明</param>
    /// <param name="Apply">把位置参数写入设置</param>
    private sealed record Member(string Name, HttpMethod Method, string PositionalLabel, string Description, Action<PluginSettings, string> Apply)
    {
        /// <summary>
        /// 子命令是否接受作者信任确认
        /// </summary>
        public bool SupportsApprove => Name is "install" or "upgrade";

        /// <summary>
        /// 子命令是否接受降级开关
        /// </summary>
        public bool SupportsAllowDowngrade => Name == "upgrade";

        /// <summary>
        /// 子命令是否接受系统插件确认
        /// </summary>
        public bool SupportsConfirmSystem => Name is "install" or "upgrade" or "uninstall" or "disable" or "reload";

        /// <summary>
        /// 子命令是否接受删除数据
        /// </summary>
        public bool SupportsRemoveData => Name == "uninstall";

        /// <summary>
        /// 子命令是否接受未签名包
        /// </summary>
        public bool SupportsAllowUnsigned => Name is "install" or "upgrade";

        /// <summary>
        /// 子命令是否接受保留身份覆盖
        /// </summary>
        public bool SupportsOverrideReservedIdentity => Name is "install" or "upgrade";

        /// <summary>
        /// 用法里的额外选项
        /// </summary>
        public string ExtraOptions => Name switch
        {
            "install" => " [--approve] [--allow-unsigned] [--override-reserved-identity] [--confirm-system]",
            "upgrade" => " [--approve] [--allow-downgrade] [--allow-unsigned] [--override-reserved-identity] [--confirm-system]",
            "uninstall" => " [--confirm-system] [--remove-data]",
            "disable" or "reload" => " [--confirm-system]",
            _ => string.Empty
        };

        /// <summary>
        /// 位置参数说明
        /// </summary>
        public string PositionalHelp => PositionalLabel == ".fpkg"
            ? ".fpkg package to upload."
            : "Plugin id to operate on.";
    }

    /// <summary>
    /// 插件管理子命令设置
    /// </summary>
    private sealed class PluginSettings
    {
        /// <summary>
        /// 管理面连接选项
        /// </summary>
        /// <remarks>
        /// 令牌默认取 <c>FURION_TOKEN</c>。
        /// </remarks>
        public CliConnectionOptions Connection { get; } = CliConnectionOptions.Create();

        /// <summary>
        /// .fpkg 包路径
        /// </summary>
        public string? PackagePath { get; set; }

        /// <summary>
        /// 插件标识
        /// </summary>
        public string? PluginId { get; set; }

        /// <summary>
        /// 是否只打印请求不发送
        /// </summary>
        public bool DryRun { get; set; }

        /// <summary>
        /// 是否二次确认信任不受信作者
        /// </summary>
        public bool Approve { get; set; }

        /// <summary>
        /// 是否允许降级
        /// </summary>
        public bool AllowDowngrade { get; set; }

        /// <summary>
        /// 系统级插件是否显式确认
        /// </summary>
        public bool ConfirmSystem { get; set; }

        /// <summary>
        /// 卸载时是否同时删除插件数据目录
        /// </summary>
        public bool RemoveData { get; set; }

        /// <summary>
        /// 是否对本次操作放行未签名包
        /// </summary>
        public bool AllowUnsigned { get; set; }

        /// <summary>
        /// 是否对本次操作强制放行保留身份冲突
        /// </summary>
        public bool OverrideReservedIdentity { get; set; }
    }
}
