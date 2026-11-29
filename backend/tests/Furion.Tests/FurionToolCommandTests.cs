// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Hosting;
using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// furion 命令行工具的参数校验与退出码测试
/// </summary>
/// <remarks>
/// 用子进程跑 Furion.Tool.dll。
/// 多数用例只覆盖参数校验与帮助分支。
/// 少数用例会连本机临时宿主，检查包上传与网络失败的退出码。
/// 找不到工具程序集时判失败，不静默跳过。
/// </remarks>
public sealed class FurionToolCommandTests
{
    /// <summary>
    /// 子进程等待上限
    /// </summary>
    private static readonly TimeSpan s_processTimeout = TimeSpan.FromSeconds(120);

    /// <summary>
    /// 工具程序集路径，按输出目录逐级上溯探测
    /// </summary>
    private static readonly string? s_toolDll = LocateToolDll();

    /// <summary>
    /// 无参数时打印帮助并返回零
    /// </summary>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task NoArguments_PrintsUsageAndExitsZero()
    {
        var result = await RunToolAsync([]);
        await Assert.That(result.ExitCode).IsEqualTo(0);
        await Assert.That(result.StdOut).Contains("Usage: furion");
        await Assert.That(result.StdOut).Contains("Commands:");
    }

    /// <summary>
    /// 验证无参数子命令以 0 退出并向标准输出给出内容
    /// </summary>
    /// <param name="argument">单个命令行参数</param>
    /// <param name="expected">期望的标准输出片段</param>
    [Test]
    [Arguments("--help", "Usage: furion")]
    [Arguments("schema", "$schema")]
    public async Task SingleArgumentCommand_ExitsZeroWithOutput(string argument, string expected)
    {
        var result = await RunToolAsync([argument]);
        await Assert.That(result.ExitCode).IsEqualTo(0);
        await Assert.That(result.StdOut).Contains(expected);
    }

    /// <summary>
    /// 未知子命令按用法错误返回二，并在标准错误里指出命令名
    /// </summary>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task UnknownCommand_ReportsAndExitsTwo()
    {
        var result = await RunToolAsync(["does-not-exist"]);
        await Assert.That(result.ExitCode).IsEqualTo(2);
        await Assert.That(result.StdErr).Contains("Unknown command: does-not-exist");
        await Assert.That(result.StdOut).Contains("Usage: furion");
    }

    /// <summary>
    /// 版本参数输出版本号并返回零
    /// </summary>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task VersionArgument_PrintsVersionAndExitsZero()
    {
        var result = await RunToolAsync(["--version"]);
        await Assert.That(result.ExitCode).IsEqualTo(0);
        await Assert.That(result.StdOut).Matches(@"\d+\.\d+\.\d+");
    }

    /// <summary>
    /// 版本参数与 JSON 全局选项同时使用时输出 JSON
    /// </summary>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task VersionArgument_WithJson_EmitsJson()
    {
        var result = await RunToolAsync(["--json", "--version"]);

        await Assert.That(result.ExitCode).IsEqualTo(0);
        using var document = JsonDocument.Parse(result.StdOut);
        await Assert.That(document.RootElement.GetProperty("ok").GetBoolean()).IsTrue();
        var version = document.RootElement.GetProperty("data").GetProperty("version").GetString();
        await Assert.That(string.IsNullOrWhiteSpace(version)).IsFalse();
    }

    /// <summary>
    /// 非法全局冗余级别按用法错误返回二并列出合法值
    /// </summary>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task InvalidVerbosity_ReportsUsageAndExitsTwo()
    {
        var result = await RunToolAsync(["--verbosity", "loud", "pack"]);
        await Assert.That(result.ExitCode).IsEqualTo(2);
        await Assert.That(result.StdErr).Contains("Invalid --verbosity value 'loud'");
        await Assert.That(result.StdErr).Contains("quiet or normal");
    }

    /// <summary>
    /// 帮助参数出现在子命令选项之后时仍显示子命令帮助
    /// </summary>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task HelpAfterOptions_PrintsSubcommandUsage()
    {
        var result = await RunToolAsync(["pack", "-s", "does-not-exist", "--help"]);
        await Assert.That(result.ExitCode).IsEqualTo(0);
        await Assert.That(result.StdOut).Contains("Usage: furion pack");
    }

    /// <summary>
    /// 验证用法错误以 2 退出并提示原因
    /// </summary>
    /// <param name="command">子命令</param>
    /// <param name="expected">期望的 stderr 片段</param>
    [Test]
    [Arguments("pak", "Did you mean 'pack'?")]
    [Arguments("pack", "A source staging directory is required")]
    [Arguments("diagnose", "Pass --pid <pid> or --process-name <name>")]
    [Arguments("restart", "Pass --http <base-url>")]
    [Arguments("new", "A project name is required")]
    public async Task UsageError_ExitsTwoWithHint(string command, string expected)
    {
        var result = await RunToolAsync([command]);
        await Assert.That(result.ExitCode).IsEqualTo(2);
        await Assert.That(result.StdErr).Contains(expected);
    }

    /// <summary>
    /// 验证选项错误以 2 退出并提示原因
    /// </summary>
    /// <param name="arguments">命令行参数</param>
    /// <param name="expected">期望的 stderr 片段</param>
    [Test]
    [Arguments(new[] { "pack", "-s", ".", "--nope" }, "Unknown argument: --nope")]
    [Arguments(new[] { "pack", "-s", ".", "-o" }, "requires a value")]
    [Arguments(new[] { "diagnose", "--pid", "1", "--nope" }, "Unknown argument: --nope")]
    [Arguments(new[] { "restart", "--http", "http://127.0.0.1:1", "--nope" }, "Unknown argument: --nope")]
    [Arguments(new[] { "pack", "-s", ".", "--signature-version", "0" }, "Invalid signature version: 0")]
    [Arguments(new[] { "diagnose", "--pid", "1", "--max-contexts", "0" }, "use a positive integer")]
    [Arguments(new[] { "restart", "--http", "http://127.0.0.1:1", "--timeout", "0" }, "use a positive number of seconds")]
    [Arguments(new[] { "--verbosity", "quiet", "enable", "--http", "http://127.0.0.1:1" }, "cli.usage")]
    [Arguments(new[] { "diagnose", "--pid", "not-a-number" }, "Missing or invalid value for --pid")]
    [Arguments(new[] { "new", "Acme.Plugin", "--nope" }, "Unknown argument: --nope")]
    [Arguments(new[] { "new", "Acme.Plugin", "-o" }, "Argument -o requires a value")]
    [Arguments(new[] { "install", "--http", "http://127.0.0.1:1" }, "A .fpkg package path is required")]
    [Arguments(new[] { "uninstall", "--http", "http://127.0.0.1:1" }, "A plugin id is required")]
    [Arguments(new[] { "enable", "furion-sandbox", "--nope" }, "Unknown argument: --nope")]
    public async Task OptionError_ExitsTwoWithMessage(string[] arguments, string expected)
    {
        var result = await RunToolAsync(arguments);
        await Assert.That(result.ExitCode).IsEqualTo(2);
        await Assert.That(result.StdErr).Contains(expected);
    }

    /// <summary>
    /// pack 来源目录不存在按文件 IO 错误返回五
    /// </summary>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task Pack_NonexistentSource_ExitsFive()
    {
        var result = await RunToolAsync(["pack", "-s", Path.Combine(Path.GetTempPath(), "furion-tool-missing-" + Guid.NewGuid().ToString("N"))]);
        await Assert.That(result.ExitCode).IsEqualTo(5);
        await Assert.That(result.StdErr).Contains("does not exist");
        await Assert.That(result.StdErr).Contains("plugin.io.source_not_found");
    }

    /// <summary>
    /// 清单非法时 pack 输出稳定错误码与修复建议
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task Pack_InvalidManifest_ReportsCodeAndRemediation(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            await File.WriteAllTextAsync(
                Path.Combine(directory, "furion-plugin.json"),
                "{\"id\":\"probe-plugin\",\"name\":\"Probe\",\"version\":\"1.0.0\"}",
                cancellationToken);
            var result = await RunToolAsync(["pack", "-s", directory, "-o", Path.Combine(directory, "probe.fpkg")]);
            await Assert.That(result.ExitCode).IsEqualTo(3);
            await Assert.That(result.StdErr).Contains("plugin.package.invalid_manifest");
            await Assert.That(result.StdErr).Contains("how to fix:");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// schema 写入指定文件并返回零
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task Schema_WithFile_WritesSchemaFile(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var path = Path.Combine(directory, "nested", "furion-plugin.schema.json");
            var result = await RunToolAsync(["schema", path]);
            await Assert.That(result.ExitCode).IsEqualTo(0);
            await Assert.That(File.Exists(path)).IsTrue();
            await Assert.That(await File.ReadAllTextAsync(path, cancellationToken)).Contains("$schema");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// diagnose 保留转储选项不需要值
    /// </summary>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task Diagnose_KeepDump_IsAcceptedWithoutValue()
    {
        var result = await RunToolAsync(["diagnose", "--pid", "1", "--keep-dump", "--max-contexts", "0"]);

        await Assert.That(result.ExitCode).IsEqualTo(2);
        await Assert.That(result.StdErr).Contains("use a positive integer");
    }

    /// <summary>
    /// diagnose 在 JSON 模式下标准输出只含可解析的 JSON
    /// </summary>
    /// <remarks>
    /// 保留转储之类的提示只能写标准错误，否则调用方无法解析标准输出。
    /// </remarks>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task Diagnose_JsonMode_StdOutStaysParseable()
    {
        var result = await RunToolAsync(["--json", "diagnose", "--pid", "1"]);

        await Assert.That(result.ExitCode).IsNotEqualTo(0);
        await Assert.That(string.IsNullOrWhiteSpace(result.StdOut)).IsTrue().Because("stdout must stay empty so callers can consume it as pure JSON.");
        using var document = JsonDocument.Parse(result.StdErr);
        await Assert.That(document.RootElement.ValueKind).IsEqualTo(JsonValueKind.Object);
    }

    /// <summary>
    /// 验证各子命令的帮助以 0 退出并打印用法
    /// </summary>
    /// <param name="command">子命令名</param>
    [Test]
    [Arguments("pack")]
    [Arguments("schema")]
    [Arguments("diagnose")]
    [Arguments("restart")]
    [Arguments("new")]
    public async Task Help_PrintsUsageAndExitsZero(string command)
    {
        var result = await RunToolAsync([command, "--help"]);
        await Assert.That(result.ExitCode).IsEqualTo(0);
        await Assert.That(result.StdOut).Contains("Usage: furion " + command);
    }

    /// <summary>
    /// 插件管理子命令帮助返回零并打印各自用法
    /// </summary>
    /// <param name="subcommand">插件管理子命令名</param>
    /// <returns>完成断言的任务</returns>
    [Test]
    [Arguments("install")]
    [Arguments("upgrade")]
    [Arguments("uninstall")]
    [Arguments("enable")]
    [Arguments("disable")]
    public async Task PluginSubcommand_Help_ExitsZero(string subcommand)
    {
        var result = await RunToolAsync([subcommand, "--help"]);
        await Assert.That(result.ExitCode).IsEqualTo(0);
        await Assert.That(result.StdOut).Contains("Usage: furion " + subcommand);
    }

    /// <summary>
    /// 插件管理子命令缺管理面地址返回二
    /// </summary>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task PluginSubcommand_WithoutHttp_ExitsTwo()
    {
        var result = await RunToolAsync(["disable", "furion-sandbox"]);
        await Assert.That(result.ExitCode).IsEqualTo(2);
        await Assert.That(result.StdErr).Contains("Pass --http <base-url>");
    }

    /// <summary>
    /// 验证安装或升级指向不存在的包文件时按 IO 失败退出
    /// </summary>
    /// <param name="command">子命令名</param>
    [Test]
    [Arguments("install")]
    [Arguments("upgrade")]
    public async Task MissingPackageFile_ExitsIoError(string command)
    {
        var result = await RunToolAsync([command, Path.Combine(Path.GetTempPath(), "furion-tool-missing-" + Guid.NewGuid().ToString("N") + ".fpkg"), "--http", "http://127.0.0.1:1"]);
        await Assert.That(result.ExitCode).IsEqualTo(5);
        await Assert.That(result.StdErr).Contains("Package file not found");
    }

    /// <summary>
    /// 验证包上传按流式发送完整内容且令牌取自 FURION_TOKEN 环境变量
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task Install_StreamsPackageAndReadsTokenFromEnvironment(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        WebApplication? app = null;
        try
        {
            var bytes = new byte[256 * 1024];
            for (var index = 0; index < bytes.Length; index++)
            {
                bytes[index] = (byte)(index % 251);
            }

            var packagePath = Path.Combine(directory, "acme.fpkg");
            await File.WriteAllBytesAsync(packagePath, bytes, cancellationToken);

            var captured = new TaskCompletionSource<(string? Authorization, byte[] Body)>(TaskCreationOptions.RunContinuationsAsynchronously);
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            app = builder.Build();
            app.MapPost("/plugins", async (HttpContext context) =>
            {
                using var buffer = new MemoryStream();
                await context.Request.Body.CopyToAsync(buffer, context.RequestAborted);
                captured.TrySetResult((context.Request.Headers.Authorization.ToString(), buffer.ToArray()));
                return Results.Json(new { plugins = new[] { "acme" } });
            });
            await app.StartBoundedAsync(cancellationToken: cancellationToken);

            var result = await RunToolAsync(
                ["install", packagePath, "--http", app.Urls.First()],
                new Dictionary<string, string> { ["FURION_TOKEN"] = "secret-token" });

            await Assert.That(result.ExitCode).IsEqualTo(0);
            var (authorization, body) = await captured.Task.WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);
            await Assert.That(authorization).IsEqualTo("Bearer secret-token");
            await Assert.That(body).IsEquivalentTo(bytes, CollectionOrdering.Matching);
        }
        finally
        {
            if (app is not null)
            {
                await app.StopBoundedAsync(cancellationToken: cancellationToken);
            }

            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 插件管理子命令连不上宿主按文件与网络错误返回五
    /// </summary>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task Enable_UnreachableHost_ExitsFive()
    {
        var result = await RunToolAsync(["enable", "furion-sandbox", "--http", "http://127.0.0.1:1"]);
        await Assert.That(result.ExitCode).IsEqualTo(5);
        await Assert.That(result.StdErr).Contains("Failed to reach the host management endpoint");
        await Assert.That(result.StdErr).Contains("cli.management_unreachable");
    }

    /// <summary>
    /// 插件管理子命令请求超时按文件与网络错误返回五而不是未处理异常
    /// </summary>
    /// <remarks>
    /// 端口 1 在 Linux 上立即拒绝连接、在 Windows 上可能等到超时，两条路径都必须有界失败并返回五。
    /// </remarks>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task Disable_RequestTimeout_ExitsFive()
    {
        var result = await RunToolAsync(["disable", "furion-sandbox", "--http", "http://127.0.0.1:1", "--timeout", "2"]);
        await Assert.That(result.ExitCode).IsEqualTo(5);
        await Assert.That(result.StdErr.Contains("timed out", StringComparison.Ordinal)
                || result.StdErr.Contains("Failed to reach the host management endpoint", StringComparison.Ordinal)).IsTrue();
    }

    /// <summary>
    /// 管理面子命令带 json 时失败输出结构化信封
    /// </summary>
    /// <remarks>
    /// 机器可读形态必须固定为 ok、command、error 三段，错误码取命令行工具族。
    /// </remarks>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task Enable_UnreachableHost_JsonFailureEnvelope()
    {
        var result = await RunToolAsync(["--json", "enable", "furion-sandbox", "--http", "http://127.0.0.1:1"]);

        await Assert.That(result.ExitCode).IsEqualTo(5);
        using var document = JsonDocument.Parse(result.StdErr);
        var root = document.RootElement;
        await Assert.That(root.GetProperty("ok").GetBoolean()).IsFalse();
        await Assert.That(root.GetProperty("command").GetString()).IsEqualTo("enable");
        await Assert.That(root.GetProperty("error").GetProperty("code").GetString()).IsEqualTo("cli.management_unreachable");
        await Assert.That(root.GetProperty("error").GetProperty("remediation").GetString()!).Length().IsNotEqualTo(0);
    }

    /// <summary>
    /// 人类形态失败行不着色，输出被重定向时不写 ANSI 转义
    /// </summary>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task Enable_UnreachableHost_HumanFailureHasNoAnsiEscape()
    {
        var result = await RunToolAsync(["enable", "furion-sandbox", "--http", "http://127.0.0.1:1"]);

        await Assert.That(result.ExitCode).IsEqualTo(5);
        await Assert.That(result.StdErr).DoesNotContain('\u001b');
    }

    /// <summary>
    /// 顶层帮助列出全部插件管理子命令
    /// </summary>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task Usage_ListsPluginManagementCommands()
    {
        var result = await RunToolAsync(["--help"]);
        await Assert.That(result.ExitCode).IsEqualTo(0);
        foreach (var subcommand in new[] { "install", "upgrade", "uninstall", "enable", "disable" })
        {
            await Assert.That(result.StdOut).Contains(subcommand);
        }
    }

    /// <summary>
    /// 跑一次工具子进程
    /// </summary>
    /// <remarks>
    /// 未探测到工具程序集时跳过用例并说明构建路径。
    /// 子进程标准输出与错误在限时内读尽，超时整树终止。
    /// </remarks>
    /// <param name="arguments">工具参数</param>
    /// <param name="environment">子进程附加环境变量，空时只继承父进程环境</param>
    /// <returns>退出码与输出</returns>
    private static async Task<(int ExitCode, string StdOut, string StdErr)> RunToolAsync(string[] arguments, IReadOnlyDictionary<string, string>? environment = null)
    {
        if (s_toolDll is null)
        {
            Assert.Fail("Furion.Tool.dll was not found under backend/tools/Furion.Tool/bin or the artifacts output directory. The test project references Furion.Tool for build order; rebuild the test project or the solution.");
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = "dotnet",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8
        };
        startInfo.ArgumentList.Add(s_toolDll!);
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        if (environment is not null)
        {
            foreach (var pair in environment)
            {
                startInfo.Environment[pair.Key] = pair.Value;
            }
        }

        using var process = new Process { StartInfo = startInfo };
        process.Start();
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(s_processTimeout);
        try
        {
            await process.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw new TimeoutException("furion " + string.Join(' ', arguments) + " did not exit within " + s_processTimeout.TotalSeconds.ToString("n0", CultureInfo.InvariantCulture) + " seconds.");
        }

        return (process.ExitCode, await stdout, await stderr);
    }

    /// <summary>
    /// 在输出目录的上级树里探测 Furion.Tool.dll
    /// </summary>
    /// <remarks>
    /// 探测顺序是环境变量 FURION_TOOL_DLL、同目录副本、按当前构建配置与目标框架拼出的路径。
    /// 传统布局是 tools/Furion.Tool/bin/{配置}/{目标框架}，产物目录布局是 bin/Furion.Tool/{配置}。
    /// 只按当前配置探测，不跨配置回退，不会命中其他配置的旧产物。
    /// </remarks>
    /// <returns>工具程序集路径，未找到返回空</returns>
    private static string? LocateToolDll()
    {
        var explicitPath = Environment.GetEnvironmentVariable("FURION_TOOL_DLL");
        if (!string.IsNullOrWhiteSpace(explicitPath) && File.Exists(explicitPath))
        {
            return explicitPath;
        }

        var baseDirectory = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar);
        var sibling = Path.Combine(baseDirectory, "Furion.Tool.dll");
        if (File.Exists(sibling))
        {
            return sibling;
        }

        var (configuration, targetFramework) = ResolveBuildCoordinates(baseDirectory);
        for (var directory = new DirectoryInfo(baseDirectory); directory is not null; directory = directory.Parent)
        {
            foreach (var root in new[]
            {
                Path.Combine(directory.FullName, "tools", "Furion.Tool", "bin"),
                Path.Combine(directory.FullName, "Furion.Tool")
            })
            {
                foreach (var candidate in BuildToolCandidates(root, configuration, targetFramework))
                {
                    if (File.Exists(candidate))
                    {
                        return candidate;
                    }
                }
            }
        }

        return null;
    }

    /// <summary>
    /// 从测试输出目录解析当前构建配置与目标框架
    /// </summary>
    /// <remarks>
    /// 传统布局的目录名是目标框架，其父目录名是配置。
    /// 产物目录布局的目录名就是配置，没有目标框架层。
    /// 都识别不出时按 Debug 处理。
    /// </remarks>
    /// <param name="baseDirectory">测试输出目录</param>
    /// <returns>构建配置与目标框架，后者在产物目录布局下为空串</returns>
    private static (string Configuration, string TargetFramework) ResolveBuildCoordinates(string baseDirectory)
    {
        const string fallbackConfiguration = "Debug";
        var directory = new DirectoryInfo(baseDirectory);
        if (directory.Name.StartsWith("net", StringComparison.OrdinalIgnoreCase))
        {
            return (directory.Parent?.Name ?? fallbackConfiguration, directory.Name);
        }

        if (IsConfigurationName(directory.Name))
        {
            return (directory.Name, string.Empty);
        }

        for (var current = directory.Parent; current is not null; current = current.Parent)
        {
            if (current.Name.StartsWith("net", StringComparison.OrdinalIgnoreCase))
            {
                return (current.Parent?.Name ?? fallbackConfiguration, current.Name);
            }
        }

        return (fallbackConfiguration, string.Empty);
    }

    /// <summary>
    /// 判断目录名是不是构建配置名
    /// </summary>
    /// <param name="name">目录名</param>
    /// <returns>是构建配置名返回真</returns>
    private static bool IsConfigurationName(string name) =>
        name.Equals("Debug", StringComparison.OrdinalIgnoreCase) || name.Equals("Release", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 按构建坐标拼出工具程序集的候选路径
    /// </summary>
    /// <param name="root">工具产物根目录</param>
    /// <param name="configuration">构建配置</param>
    /// <param name="targetFramework">目标框架，空串表示产物目录布局</param>
    /// <returns>候选路径，按优先级排列</returns>
    private static IEnumerable<string> BuildToolCandidates(string root, string configuration, string targetFramework)
    {
        if (targetFramework.Length > 0)
        {
            yield return Path.Combine(root, configuration, targetFramework, "Furion.Tool.dll");
            yield return Path.Combine(root, targetFramework, "Furion.Tool.dll");
        }

        yield return Path.Combine(root, configuration, "Furion.Tool.dll");
        yield return Path.Combine(root, "Furion.Tool.dll");
    }
}
