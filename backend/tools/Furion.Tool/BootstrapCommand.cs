// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using Furion.Plugins.Feeds;
using Furion.Plugins.Identity;
using System.Globalization;

namespace Furion.Tool;

/// <summary>
/// bootstrap 子命令处理器
/// </summary>
/// <remarks>
/// 从插件源下载官方插件包到随宿主分发目录。
/// 宿主启动时离线安装这些包，启动时不访问网络。
/// </remarks>
internal static class BootstrapCommand
{
    /// <summary>
    /// 执行 bootstrap 子命令
    /// </summary>
    /// <param name="args">bootstrap 之后的命令行参数</param>
    /// <returns>进程退出码，取值见顶层用法里的退出码表</returns>
    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length > 0 && args[0] is "-h" or "--help")
        {
            PrintUsage();
            return CliExitCodes.Success;
        }

        if (!TryParse(args, out var settings, out var error))
        {
            CliOutput.WriteFailure("bootstrap", new CliFailure(CliErrorCodes.Usage, error, "Run 'furion bootstrap --help' for the accepted options."));
            if (!CliAmbient.Globals.Json)
            {
                PrintUsage();
            }

            return CliExitCodes.UsageError;
        }

        string? outputFull = null;
        string bundledDirectory;
        if (settings.BundledDirectory is not null)
        {
            bundledDirectory = Path.GetFullPath(settings.BundledDirectory);
            if (File.Exists(bundledDirectory))
            {
                CliOutput.WriteFailure("bootstrap", new CliFailure(CliErrorCodes.Usage,
                    $"The bundled directory path is a file: {bundledDirectory}",
                    "Pass --bundled with a directory path, matching Furion:PluginHost:BundledDirectory."));
                return CliExitCodes.UsageError;
            }
        }
        else
        {
            outputFull = Path.GetFullPath(settings.OutputDirectory!);
            if (!Directory.Exists(outputFull))
            {
                CliOutput.WriteFailure("bootstrap", new CliFailure(CliErrorCodes.Usage,
                    $"The host output directory does not exist or is not a directory: {outputFull}",
                    "Build the host first, then pass its output directory (AppContext.BaseDirectory), for example bin/Debug/net11.0."));
                return CliExitCodes.UsageError;
            }

            bundledDirectory = Path.Combine(outputFull, FurionFeedDefaults.BundledDirectoryName);
        }

        if (!FurionFeedClient.TryCreate(settings.Source!, out var client, out var sourceError))
        {
            CliOutput.WriteFailure("bootstrap", new CliFailure(CliErrorCodes.Usage, sourceError, "Pass --source with an http(s) feed index URL or a local folder."));
            return CliExitCodes.UsageError;
        }

        Directory.CreateDirectory(bundledDirectory);
        var stored = new List<FurionFeedClient.StoredPackage>(settings.Plugins.Count);
        try
        {
            foreach (var (pluginId, version) in settings.Plugins)
            {
                CliOutput.WriteHuman($"Fetching {pluginId} from {client!.Location}...");
                var resolution = await client.ResolveAsync(pluginId, version, CliAmbient.CancellationToken).ConfigureAwait(false);
                var destination = Path.Combine(bundledDirectory, pluginId + FurionDefaults.PluginPackageExtension);
                var package = await client.MaterializeAsync(resolution, destination, CliAmbient.CancellationToken).ConfigureAwait(false);
                stored.Add(package);
                CliOutput.WriteHuman($"  {package.PluginId} {package.Version} ({FormatSize(package.SizeBytes)}) -> {package.Path}");
            }
        }
        catch (FurionPluginFeedException exception)
        {
            return FurionFeedClient.ReportFailure("bootstrap", exception);
        }

        CliOutput.WriteResult($"Bundled {stored.Count} plugin(s) into {bundledDirectory}. Start the host to install them offline.");
        CliOutput.WriteSuccess("bootstrap", new
        {
            output = outputFull,
            bundledDirectory,
            source = settings.Source,
            packages = stored.Select(static package => new
            {
                pluginId = package.PluginId,
                version = package.Version,
                path = package.Path,
                sizeBytes = package.SizeBytes,
                sha256 = package.Sha256
            })
        });
        return CliExitCodes.Success;
    }

    /// <summary>
    /// 解析 bootstrap 子命令参数
    /// </summary>
    /// <param name="args">bootstrap 之后的命令行参数</param>
    /// <param name="settings">解析结果</param>
    /// <param name="error">错误提示</param>
    /// <returns>解析成功返回真，否则返回假</returns>
    private static bool TryParse(string[] args, out BootstrapSettings settings, out string error)
    {
        settings = new BootstrapSettings();
        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "-o" or "--output":
                    if (!CliConnectionOptions.TryReadValue(args, ref index, out var output))
                    {
                        error = "Missing value for --output.";
                        return false;
                    }

                    settings.OutputDirectory = output;
                    break;
                case "--bundled" or "--bundled-directory":
                    if (!CliConnectionOptions.TryReadValue(args, ref index, out var bundled))
                    {
                        error = "Missing value for --bundled.";
                        return false;
                    }

                    settings.BundledDirectory = bundled;
                    break;
                case "--source" or "--feed":
                    if (!CliConnectionOptions.TryReadValue(args, ref index, out var source))
                    {
                        error = "Missing value for --source.";
                        return false;
                    }

                    settings.Source = source;
                    break;
                case "--plugin":
                    if (!CliConnectionOptions.TryReadValue(args, ref index, out var plugin))
                    {
                        error = "Missing value for --plugin.";
                        return false;
                    }

                    if (!TryParsePlugin(plugin, out var pluginId, out var version, out var pluginError))
                    {
                        error = pluginError;
                        return false;
                    }

                    if (settings.Plugins.Any(item => string.Equals(item.Id, pluginId, StringComparison.Ordinal)))
                    {
                        error = $"Plugin '{pluginId}' is listed more than once.";
                        return false;
                    }

                    settings.Plugins.Add((pluginId, version));
                    break;
                default:
                    error = $"Unknown argument: {args[index]}";
                    return false;
            }
        }

        if (!string.IsNullOrWhiteSpace(settings.OutputDirectory) && !string.IsNullOrWhiteSpace(settings.BundledDirectory))
        {
            error = "Pass either --output or --bundled, not both.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(settings.OutputDirectory) && string.IsNullOrWhiteSpace(settings.BundledDirectory))
        {
            error = "Pass --output <host-output-dir> or --bundled <bundled-directory>.";
            return false;
        }

        if (settings.Plugins.Count == 0)
        {
            foreach (var pluginId in FurionFeedDefaults.OfficialPluginIds)
            {
                settings.Plugins.Add((pluginId, null));
            }
        }

        error = string.Empty;
        return true;
    }

    /// <summary>
    /// 解析插件标识与版本文本
    /// </summary>
    /// <param name="text">形如 <c>id</c> 或 <c>id@version</c> 的文本</param>
    /// <param name="pluginId">解析出的插件标识</param>
    /// <param name="version">解析出的版本，未写时为空</param>
    /// <param name="error">错误提示</param>
    /// <returns>文本合法返回真</returns>
    private static bool TryParsePlugin(string text, out string pluginId, out string? version, out string error)
    {
        pluginId = string.Empty;
        version = null;
        error = string.Empty;
        var separator = text.IndexOf('@', StringComparison.Ordinal);
        pluginId = separator < 0 ? text : text[..separator];
        version = separator < 0 ? null : text[(separator + 1)..];
        if (!FurionPluginIds.IsValid(pluginId))
        {
            error = $"Invalid plugin id '{pluginId}'; use lowercase letters, digits and single hyphens.";
            return false;
        }

        if (version is not null && !FurionSemanticVersion.TryParse(version, out _))
        {
            error = $"Invalid plugin version '{version}'; use a semantic version such as 1.2.3.";
            return false;
        }

        return true;
    }

    /// <summary>
    /// 把字节数格式化为易读文本
    /// </summary>
    /// <param name="bytes">字节数</param>
    /// <returns>易读文本</returns>
    private static string FormatSize(long bytes) =>
        bytes >= 1024 * 1024
            ? (bytes / (1024.0 * 1024.0)).ToString("0.0", CultureInfo.InvariantCulture) + " MiB"
            : (bytes / 1024.0).ToString("0.0", CultureInfo.InvariantCulture) + " KiB";

    /// <summary>
    /// 打印 bootstrap 子命令用法
    /// </summary>
    private static void PrintUsage()
    {
        Console.WriteLine("Usage: furion bootstrap (--output <host-output-dir> | --bundled <bundled-directory>) [--source <feed>] [--plugin <id[@version]>]...");
        Console.WriteLine();
        Console.WriteLine("Downloads the official plugins (furion-identity and furion-sandbox by default) into the host bundled directory.");
        Console.WriteLine("The host installs them offline at startup; the host itself never downloads plugins.");
        Console.WriteLine();
        Console.WriteLine("Options:");
        Console.WriteLine("  -o, --output <dir>    Host output directory (AppContext.BaseDirectory), for example bin/Debug/net11.0; writes into <dir>/furion-bundled.");
        Console.WriteLine("      --bundled <dir>   Exact bundled directory matching Furion:PluginHost:BundledDirectory; writes <id>.fpkg files directly there.");
        Console.WriteLine("      --source <feed>   Feed index URL or local folder; default is " + FurionFeedDefaults.OfficialFeedLocation + ".");
        Console.WriteLine("      --plugin <id[@version]>  Plugin to download; repeat to choose several; default is furion-identity and furion-sandbox.");
        Console.WriteLine("  -h, --help            Show this help.");
        Console.WriteLine();
        foreach (var line in CliExitCodes.DescribeAll())
        {
            Console.WriteLine(line);
        }
    }

    /// <summary>
    /// bootstrap 子命令设置
    /// </summary>
    private sealed class BootstrapSettings
    {
        /// <summary>
        /// 宿主输出目录
        /// </summary>
        public string? OutputDirectory { get; set; }

        /// <summary>
        /// 随宿主分发目录
        /// </summary>
        /// <remarks>
        /// 对应宿主配置 <c>Furion:PluginHost:BundledDirectory</c>。
        /// </remarks>
        public string? BundledDirectory { get; set; }

        /// <summary>
        /// 插件源位置
        /// </summary>
        /// <remarks>
        /// 默认 <c>https://fpkg.net/feed/index.json</c>。
        /// </remarks>
        public string Source { get; set; } = FurionFeedDefaults.OfficialFeedLocation;

        /// <summary>
        /// 要下载的插件标识与可选版本
        /// </summary>
        /// <remarks>
        /// 为空时下载官方默认插件。
        /// </remarks>
        public List<(string Id, string? Version)> Plugins { get; } = [];
    }
}
