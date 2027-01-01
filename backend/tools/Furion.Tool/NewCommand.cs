// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using Furion.Plugins.Identity;
using Furion.Plugins.Storage;
using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Furion.Tool;

/// <summary>
/// new 子命令处理器
/// </summary>
/// <remarks>
/// 生成新插件项目骨架。
/// </remarks>
internal static partial class NewCommand
{
    /// <summary>
    /// dotnet new 模板包标识
    /// </summary>
    private const string TemplatePackageId = "Furion.Plugin.Template";

    /// <summary>
    /// dotnet new 模板短名
    /// </summary>
    private const string TemplateShortName = "furion-plugin";

    /// <summary>
    /// 执行 new 子命令
    /// </summary>
    /// <param name="args">new 之后的命令行参数</param>
    /// <returns>成功为 0，参数错误为 2，IO 错误为 5，取消为 130，其他失败为 1</returns>
    public static async Task<int> RunAsync(string[] args)
    {
        try
        {
            return await RunCoreAsync(args).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (CliAmbient.CancellationToken.IsCancellationRequested)
        {
            CliOutput.WriteFailure("new", new CliFailure(CliErrorCodes.Canceled, "The command was canceled.", null));
            return CliExitCodes.Canceled;
        }
    }

    /// <summary>
    /// 执行 new 子命令主体
    /// </summary>
    /// <param name="args">new 之后的命令行参数</param>
    /// <returns>退出码</returns>
    private static async Task<int> RunCoreAsync(string[] args)
    {
        if (args.Length > 0 && args[0] is "-h" or "--help")
        {
            PrintUsage();
            return 0;
        }

        if (!TryParse(args, out var settings, out var error))
        {
            CliOutput.WriteFailure("new",
                new CliFailure(CliErrorCodes.Usage, error ?? "Invalid arguments.",
                    "Run 'furion new --help' for the accepted options."));
            if (!CliAmbient.Globals.Json)
            {
                PrintUsage();
            }

            return CliExitCodes.UsageError;
        }

        if (!await EnsureTemplateInstalledAsync().ConfigureAwait(false))
        {
            return CliExitCodes.IOError;
        }

        var dotnetArgs = new List<string> { "new", TemplateShortName, "-n", settings.Name, "--no-update-check" };
        if (!string.IsNullOrWhiteSpace(settings.Output))
        {
            dotnetArgs.Add("-o");
            dotnetArgs.Add(settings.Output);
        }

        dotnetArgs.Add("--Shape");
        dotnetArgs.Add(settings.Shape);
        if (!string.IsNullOrWhiteSpace(settings.PluginId))
        {
            dotnetArgs.Add("--PluginId");
            dotnetArgs.Add(settings.PluginId);
        }

        if (!string.IsNullOrWhiteSpace(settings.Author))
        {
            dotnetArgs.Add("--Author");
            dotnetArgs.Add(settings.Author);
        }

        if (!string.IsNullOrWhiteSpace(settings.Company))
        {
            dotnetArgs.Add("--Company");
            dotnetArgs.Add(settings.Company);
        }

        if (!string.IsNullOrWhiteSpace(settings.License))
        {
            dotnetArgs.Add("--License");
            dotnetArgs.Add(settings.License);
        }

        if (settings.Razor)
        {
            dotnetArgs.Add("--Views");
            dotnetArgs.Add("Razor");
        }
        else if (!string.Equals(settings.Views, "None", StringComparison.Ordinal))
        {
            dotnetArgs.Add("--Views");
            dotnetArgs.Add(settings.Views);
        }

        var capture = CliAmbient.Globals.Json;
        var exitCode = await RunDotnetAsync(dotnetArgs, capture).ConfigureAwait(false);
        if (exitCode < 0)
        {
            CliOutput.WriteFailure("new", new CliFailure(
                CliErrorCodes.DotnetTimeout,
                $"dotnet new did not finish within {s_dotnetCommandTimeout.TotalMinutes:0} minutes and was stopped.",
                "Check that the SDK and NuGet sources are reachable, then retry with a longer-running terminal."));
            return CliExitCodes.InternalError;
        }

        var mapped = MapDotnetNewExitCode(exitCode);
        if (mapped != CliExitCodes.Success)
        {
            var detail = string.IsNullOrWhiteSpace(LastCapturedOutput) ? null : LastCapturedOutput.ReplaceLineEndings(" ");
            CliOutput.WriteFailure("new", new CliFailure(
                CliErrorCodes.DotnetFailed,
                $"dotnet new failed with exit code {exitCode}.",
                "Check the template version and the project arguments, then retry.",
                Detail: detail));
            return mapped;
        }

        if (capture)
        {
            CliOutput.WriteSuccess("new", new { name = settings.Name, output = settings.Output, shape = settings.Shape });
        }

        return mapped;
    }

    /// <summary>
    /// 映射 dotnet new 退出码
    /// </summary>
    /// <param name="exitCode">dotnet new 退出码</param>
    /// <returns>成功为 0，用法错误为 2，IO 错误为 5，其他为 1</returns>
    private static int MapDotnetNewExitCode(int exitCode)
    {
        return exitCode switch
        {
            CliExitCodes.Success => CliExitCodes.Success,
            2 => CliExitCodes.UsageError,
            5 => CliExitCodes.IOError,
            _ => CliExitCodes.InternalError
        };
    }

    /// <summary>
    /// 确认插件模板已安装，缺失时安装
    /// </summary>
    /// <returns>模板可用返回真，否则返回假</returns>
    private static async Task<bool> EnsureTemplateInstalledAsync()
    {
        var listExit = await RunDotnetAsync(["new", "list", TemplateShortName], capture: true).ConfigureAwait(false);
        if (listExit == 0 && IsTemplateListed(LastCapturedOutput))
        {
            await WarnIfTemplateOutdatedAsync().ConfigureAwait(false);
            return true;
        }

        var localPackage = FindLocalTemplatePackage();
        if (localPackage is null)
        {
            CliOutput.WriteFailure("new", new CliFailure(
                CliErrorCodes.PackageNotFound,
                $"The '{TemplateShortName}' template is not installed and no local template package was found.",
                "Run `dotnet new install Furion.Plugin.Template`, or `dotnet new install <nupkg>` for a locally packed template."));
            return false;
        }

        CliOutput.WriteHuman($"Installing template from local package: {localPackage}");
        var captureInstall = CliAmbient.Globals.Json;
        var installExit = await RunDotnetAsync(["new", "install", localPackage], capture: captureInstall).ConfigureAwait(false);
        if (installExit != 0)
        {
            var detail = captureInstall && !string.IsNullOrWhiteSpace(LastCapturedOutput)
                ? LastCapturedOutput.ReplaceLineEndings(" ")
                : null;
            CliOutput.WriteFailure("new",
                new CliFailure(CliErrorCodes.PackageUnreadable, $"Failed to install template package: {localPackage}",
                    "Install the package manually with `dotnet new install` and retry.", Detail: detail));
            return false;
        }

        return true;
    }

    /// <summary>
    /// 检查模板是否出现在列表输出里
    /// </summary>
    /// <param name="output">dotnet new list 的输出文本</param>
    /// <returns>列出模板时返回真</returns>
    private static bool IsTemplateListed(string output)
    {
        foreach (var token in output.Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            if (string.Equals(token, TemplateShortName, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 已安装模板低于本地包时打印警告
    /// </summary>
    private static async Task WarnIfTemplateOutdatedAsync()
    {
        if (await RunDotnetAsync(["new", "details", TemplatePackageId], capture: true, englishOutput: true).ConfigureAwait(false) != 0)
        {
            return;
        }

        var installed = ParseInstalledTemplateVersion(LastCapturedOutput);
        var local = FindLocalTemplatePackage();
        var localVersion = local is null ? null : ParseTemplateVersion(local)?.ToString();
        if (IsTemplateVersionOlder(installed, localVersion))
        {
            CliOutput.WriteWarning("new.template_stale", $"the installed 'furion-plugin' template is older than the local package {local}; reinstall it with 'dotnet new install \"{local}\" --force'.");
        }
    }

    /// <summary>
    /// 从模板详情输出取已安装版本
    /// </summary>
    /// <param name="output">dotnet new details 的输出文本</param>
    /// <returns>版本字符串，取不到为空</returns>
    internal static string? ParseInstalledTemplateVersion(string? output)
    {
        if (string.IsNullOrEmpty(output))
        {
            return null;
        }

        var match = TemplateVersionPattern().Match(output);
        return match.Success ? match.Groups[1].Value : null;
    }

    /// <summary>
    /// 模板详情里的版本行
    /// </summary>
    [GeneratedRegex(@"Package\s+version:\s*([0-9]+\.[0-9]+\.[0-9]+(?:-[0-9A-Za-z.-]+)?(?:\+[0-9A-Za-z.-]+)?)")]
    private static partial Regex TemplateVersionPattern();

    /// <summary>
    /// 比较已安装模板版本是否低于本地包
    /// </summary>
    /// <param name="installedVersion">已安装版本</param>
    /// <param name="localVersion">本地包版本</param>
    /// <returns>已安装更旧时返回真</returns>
    internal static bool IsTemplateVersionOlder(string? installedVersion, string? localVersion)
    {
        if (string.IsNullOrWhiteSpace(installedVersion) || string.IsNullOrWhiteSpace(localVersion))
        {
            return false;
        }

        if (FurionSemanticVersion.TryParse(installedVersion, out var installed) && FurionSemanticVersion.TryParse(localVersion, out var local))
        {
            return installed < local;
        }

        return Version.TryParse(installedVersion, out var installedValue)
               && Version.TryParse(localVersion, out var localValue)
               && installedValue < localValue;
    }

    /// <summary>
    /// 本地模板包候选目录，相对仓库根
    /// </summary>
    private static readonly string[] s_localPackageDirectories =
    [
        Path.Combine("backend", "templates", "Furion.Plugin.Template", "bin", "Release"),
        Path.Combine("backend", "templates", "Furion.Plugin.Template", "bin", "Debug"),
        Path.Combine("backend", "artifacts", "nuget")
    ];

    /// <summary>
    /// 从当前目录向上查找本地模板 nupkg
    /// </summary>
    /// <returns>找到的模板包路径，未找到为空</returns>
    private static string? FindLocalTemplatePackage()
    {
        var root = FindRepositoryRoot();
        if (root is null)
        {
            return null;
        }

        var candidates = new List<(string Path, int Priority, FurionSemanticVersion Version)>();
        for (var priority = 0; priority < s_localPackageDirectories.Length; priority++)
        {
            var directory = Path.Combine(root.FullName, s_localPackageDirectories[priority]);
            if (!Directory.Exists(directory))
            {
                continue;
            }

            foreach (var path in Directory.GetFiles(directory, "Furion.Plugin.Template.*.nupkg"))
            {
                if (path.EndsWith(".snupkg", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var version = ParseTemplateVersion(path);
                if (version is not null)
                {
                    candidates.Add((path, priority, version));
                }
            }
        }

        return candidates
            .OrderByDescending(static item => item.Version)
            .ThenBy(static item => item.Priority)
            .ThenByDescending(static item => item.Path, StringComparer.OrdinalIgnoreCase)
            .Select(static item => item.Path)
            .FirstOrDefault();
    }

    /// <summary>
    /// 向上定位仓库根
    /// </summary>
    /// <returns>仓库根目录，未找到为空</returns>
    internal static DirectoryInfo? FindRepositoryRoot()
    {
        DirectoryInfo? solutionCandidate = null;
        for (var directory = new DirectoryInfo(Environment.CurrentDirectory);
             directory is not null;
             directory = directory.Parent)
        {
            if (Directory.Exists(Path.Combine(directory.FullName, ".git")))
            {
                return directory;
            }

            solutionCandidate ??= File.Exists(Path.Combine(directory.FullName, "Furion.sln")) ? directory : null;
        }

        return solutionCandidate;
    }

    /// <summary>
    /// 从模板包文件名解析版本
    /// </summary>
    /// <param name="path">nupkg 路径</param>
    /// <returns>可比较版本，解析失败为空</returns>
    private static FurionSemanticVersion? ParseTemplateVersion(string path)
    {
        var name = Path.GetFileNameWithoutExtension(path);
        const string prefix = "Furion.Plugin.Template.";
        var version = name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) ? name[prefix.Length..] : name;
        return FurionSemanticVersion.TryParse(version, out var parsed) ? parsed : null;
    }

    /// <summary>
    /// 解析 new 子命令参数
    /// </summary>
    /// <param name="args">new 之后的命令行参数</param>
    /// <param name="settings">解析结果</param>
    /// <param name="error">错误消息</param>
    /// <returns>解析成功返回真，否则返回假</returns>
    private static bool TryParse(string[] args, out NewSettings settings, out string? error)
    {
        settings = new NewSettings();
        var positional = new List<string>();

        for (var index = 0; index < args.Length; index++)
        {
            switch (args[index])
            {
                case "--razor":
                    settings.Razor = true;
                    settings.Views = "Razor";
                    break;
                case "--views" or "--Views" or "-V":
                    if (index + 1 >= args.Length || args[index + 1].StartsWith('-'))
                    {
                        error = "Argument --views requires one of: None, Razor, Root, Admin.";
                        return false;
                    }

                    var views = args[++index];
                    if (views is not ("None" or "Razor" or "Root" or "Admin"))
                    {
                        error = $"Unknown views shape '{views}'. Expected one of: None, Razor, Root, Admin.";
                        return false;
                    }

                    settings.Views = views;
                    settings.Razor = string.Equals(views, "Razor", StringComparison.Ordinal);
                    break;
                case "--shape" or "--Shape":
                    if (index + 1 >= args.Length || args[index + 1].StartsWith('-'))
                    {
                        error = "Argument --shape requires one of: in-process, process, frontend, root-frontend.";
                        return false;
                    }

                    var shape = args[++index];
                    if (shape is not ("in-process" or "process" or "frontend" or "root-frontend"))
                    {
                        error = $"Unknown plugin shape '{shape}'. Expected one of: in-process, process, frontend, root-frontend.";
                        return false;
                    }

                    settings.Shape = shape;
                    break;
                case "--plugin-id" or "--PluginId":
                    if (index + 1 >= args.Length || args[index + 1].StartsWith('-'))
                    {
                        error = "Argument --plugin-id requires a value.";
                        return false;
                    }

                    settings.PluginId = args[++index];
                    break;
                case "--author" or "--Author":
                    if (index + 1 >= args.Length || args[index + 1].StartsWith('-'))
                    {
                        error = "Argument --author requires a value.";
                        return false;
                    }

                    settings.Author = args[++index];
                    break;
                case "--company" or "--Company":
                    if (index + 1 >= args.Length || args[index + 1].StartsWith('-'))
                    {
                        error = "Argument --company requires a value.";
                        return false;
                    }

                    settings.Company = args[++index];
                    break;
                case "--license" or "--License":
                    if (index + 1 >= args.Length || args[index + 1].StartsWith('-'))
                    {
                        error = "Argument --license requires a value.";
                        return false;
                    }

                    settings.License = args[++index];
                    break;
                case "-o" or "--output":
                    if (index + 1 >= args.Length || args[index + 1].StartsWith('-'))
                    {
                        error = "Argument -o requires a value.";
                        return false;
                    }

                    settings.Output = args[++index];
                    break;
                default:
                    if (args[index].StartsWith('-'))
                    {
                        error = $"Unknown argument: {args[index]}";
                        return false;
                    }

                    positional.Add(args[index]);
                    break;
            }
        }

        if (settings.Shape is "process" && !string.Equals(settings.Views, "None", StringComparison.Ordinal))
        {
            error = "The 'process' shape does not render server views; pass --views None or choose the in-process shape.";
            return false;
        }
        if (settings.Shape is "frontend" or "root-frontend"
            && !string.Equals(settings.Views, "None", StringComparison.Ordinal))
        {
            error = $"The '{settings.Shape}' shape does not render server views; pass --views None or choose the in-process shape.";
            return false;
        }
        if (positional.Count == 0)
        {
            error = "A project name is required: furion new <name> [options]";
            return false;
        }

        if (positional.Count > 1)
        {
            error = $"Unexpected positional argument: {positional[1]}. Pass one project name; move options after it.";
            return false;
        }

        settings.Name = positional[0];
        if (!IsValidProjectName(settings.Name))
        {
            error = $"The project name '{settings.Name}' is not valid: use letters, digits, '_' or '.', start with a letter or '_', do not start a segment with a digit, and avoid C# keywords.";
            return false;
        }

        if (!string.IsNullOrWhiteSpace(settings.PluginId) && !IsValidPluginId(settings.PluginId))
        {
            error = $"The plugin id '{settings.PluginId}' is not valid: use lowercase letters and digits joined by single hyphens, at most 128 characters, and avoid reserved ids.";
            return false;
        }

        error = null;
        return true;
    }

    /// <summary>
    /// C# 保留关键字
    /// </summary>
    private static readonly HashSet<string> s_csharpKeywords = new(StringComparer.Ordinal)
    {
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked",
        "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else",
        "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for",
        "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
        "long", "namespace", "new", "null", "object", "operator", "out", "override", "params",
        "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed", "short",
        "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw", "true",
        "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual",
        "void", "volatile", "while"
    };

    /// <summary>
    /// 校验项目名是否合法
    /// </summary>
    /// <remarks>
    /// 按命名空间字符规则校验，并避开 C# 关键字。
    /// </remarks>
    /// <param name="name">项目名</param>
    /// <returns>合法返回真</returns>
    private static bool IsValidProjectName(string name)
    {
        if (string.IsNullOrWhiteSpace(name) || name[0] == '.')
        {
            return false;
        }

        for (var index = 0; index < name.Length; index++)
        {
            var character = name[index];
            if (character == '.')
            {
                if (index == 0 || index == name.Length - 1 || name[index - 1] == '.')
                {
                    return false;
                }

                continue;
            }

            if (!char.IsAsciiLetterOrDigit(character) && character != '_')
            {
                return false;
            }

            if (index == 0 && char.IsAsciiDigit(character))
            {
                return false;
            }

            if (index > 0 && name[index - 1] == '.' && char.IsAsciiDigit(character))
            {
                return false;
            }
        }

        foreach (var segment in name.Split('.'))
        {
            if (s_csharpKeywords.Contains(segment))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 大脑认证入口独占的路由段
    /// </summary>
    /// <remarks>
    /// 不能作为插件标识。
    /// </remarks>
    private const string ReservedAuthRouteSegment = "auth";

    /// <summary>
    /// 校验插件标识符合命名规则
    /// </summary>
    /// <remarks>
    /// 合法标识由小写字母、数字与单个连字符组成，最长 128 个字符。
    /// 保留标识、官方前缀与 Windows 保留设备名不能用。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>合法返回真</returns>
    private static bool IsValidPluginId(string pluginId)
    {
        if (pluginId.StartsWith("furion-", StringComparison.Ordinal)
            || string.Equals(pluginId, FurionDefaults.BrainId, StringComparison.Ordinal)
            || string.Equals(pluginId, ReservedAuthRouteSegment, StringComparison.Ordinal)
            || FurionPluginIds.IsReservedDataDirectoryName(pluginId)
            || FurionReservedDeviceNames.IsReservedPortName(pluginId))
        {
            return false;
        }

        return FurionPluginIds.IsValid(pluginId);
    }

    /// <summary>
    /// dotnet 命令等待上限，5 分钟
    /// </summary>
    private static readonly TimeSpan s_dotnetCommandTimeout = TimeSpan.FromMinutes(5);

    /// <summary>
    /// 运行 dotnet 命令并等待退出
    /// </summary>
    /// <param name="arguments">dotnet 之后的参数列表</param>
    /// <param name="capture">是否捕获标准输出与错误输出，为真时不转发到控制台</param>
    /// <param name="englishOutput">是否强制 dotnet 输出英文，默认假</param>
    /// <returns>进程退出码，超时返回 -1</returns>
    private static Task<int> RunDotnetAsync(IReadOnlyList<string> arguments, bool capture, bool englishOutput = false)
        => RunProcessAsync("dotnet", arguments, capture, englishOutput);

    /// <summary>
    /// 运行外部进程并等待退出
    /// </summary>
    /// <remarks>
    /// 用户中断时终止命令。
    /// 超过等待上限只终止本次命令并返回 -1。
    /// </remarks>
    /// <param name="fileName">可执行文件名</param>
    /// <param name="arguments">参数列表</param>
    /// <param name="capture">是否捕获标准输出与错误输出</param>
    /// <param name="englishOutput">是否强制 dotnet 输出英文，默认假</param>
    /// <returns>进程退出码，超时返回 -1</returns>
    /// <exception cref="OperationCanceledException">用户取消时抛出</exception>
    internal static async Task<int> RunProcessAsync(string fileName, IReadOnlyList<string> arguments, bool capture, bool englishOutput = false)
    {
        using var nullInput = File.OpenNullHandle();
        var startInfo = new ProcessStartInfo
        {
            FileName = fileName,
            RedirectStandardOutput = capture,
            RedirectStandardError = capture,
            UseShellExecute = false,
            StandardInputHandle = nullInput,
            InheritedHandles = []
        };

        if (englishOutput)
        {
            startInfo.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
        }

        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(CliAmbient.CancellationToken);
        timeout.CancelAfter(s_dotnetCommandTimeout);
        LastCapturedOutput = string.Empty;
        try
        {
            if (!capture)
            {
                var status = await Process.RunAsync(startInfo, timeout.Token).ConfigureAwait(false);
                return status.Canceled ? CanceledOrTimeout() : status.ExitCode;
            }

            var output = await Process.RunAndCaptureTextAsync(startInfo, timeout.Token).ConfigureAwait(false);
            if (output.ExitStatus.Canceled)
            {
                return CanceledOrTimeout();
            }

            LastCapturedOutput = output.StandardOutput + Environment.NewLine + output.StandardError;
            return output.ExitStatus.ExitCode;
        }
        catch (OperationCanceledException) when (CliAmbient.CancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return ReportTimeout();
        }
    }

    /// <summary>
    /// 区分用户取消与命令超时
    /// </summary>
    /// <returns>超时返回 -1</returns>
    /// <exception cref="OperationCanceledException">用户取消时抛出</exception>
    private static int CanceledOrTimeout()
    {
        return CliAmbient.CancellationToken.IsCancellationRequested
            ? throw new OperationCanceledException(CliAmbient.CancellationToken)
            : ReportTimeout();
    }

    /// <summary>
    /// 记录 dotnet 命令超时
    /// </summary>
    /// <returns>固定返回 -1</returns>
    private static int ReportTimeout()
    {
        LastCapturedOutput = "dotnet command timed out.";
        return -1;
    }

    /// <summary>
    /// 最近一次 dotnet 输出，默认空
    /// </summary>
    private static string LastCapturedOutput { get; set; } = string.Empty;

    /// <summary>
    /// 打印 new 子命令用法
    /// </summary>
    private static void PrintUsage()
    {
        Console.WriteLine("Usage: furion new <name> [options]");
        Console.WriteLine();
        Console.WriteLine("Scaffold a new Furion plugin project from the furion-plugin template.");
        Console.WriteLine();
        Console.WriteLine("Arguments:");
        Console.WriteLine("  <name>      Project and plugin name, e.g. Furion.MyPlugin.");
        Console.WriteLine();
        Console.WriteLine("Options:");
        Console.WriteLine("  -o, --output <dir>  Output directory; defaults to ./<name>.");
        Console.WriteLine("      --shape <shape>  Plugin shape: in-process (default), process, frontend or root-frontend.");
        Console.WriteLine("      --views <shape>  Views shape: None (default), Razor, Root or Admin (in-process only).");
        Console.WriteLine("      --plugin-id <id> Plugin identifier; defaults to a name-derived value.");
        Console.WriteLine("      --author <name>  Manifest author; defaults to the template value.");
        Console.WriteLine("      --company <name> Manifest company; defaults to the template value.");
        Console.WriteLine("      --license <id>   SPDX license identifier; defaults to the template value.");
        Console.WriteLine("      --razor         Alias of --views Razor.");
        Console.WriteLine("  -V, --Views <shape> Alias of --views.");
        Console.WriteLine("  -h, --help          Show this help.");
        Console.WriteLine();
        foreach (var line in CliExitCodes.DescribeAll())
        {
            Console.WriteLine(line);
        }

        Console.WriteLine();
        Console.WriteLine("A globally installed furion CLI needs the template installed once:");
        Console.WriteLine("  dotnet new install Furion.Plugin.Template");
    }

    /// <summary>
    /// new 子命令设置
    /// </summary>
    private sealed class NewSettings
    {
        /// <summary>
        /// 项目与插件名，默认空
        /// </summary>
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// 输出目录，为空时由模板按项目名决定
        /// </summary>
        public string? Output { get; set; }

        /// <summary>
        /// 是否生成 Razor 视图
        /// </summary>
        public bool Razor { get; set; }

        /// <summary>
        /// 模板视图形态，默认 <c>None</c>
        /// </summary>
        public string Views { get; set; } = "None";

        /// <summary>
        /// 插件形态，默认 <c>in-process</c>
        /// </summary>
        public string Shape { get; set; } = "in-process";

        /// <summary>
        /// 插件标识，为空时由模板从项目名派生
        /// </summary>
        public string? PluginId { get; set; }

        /// <summary>
        /// 清单作者，空时用模板默认值
        /// </summary>
        public string? Author { get; set; }

        /// <summary>
        /// 清单公司，空时用模板默认值
        /// </summary>
        public string? Company { get; set; }

        /// <summary>
        /// 清单许可证标识，空时用模板默认值
        /// </summary>
        public string? License { get; set; }
    }
}
