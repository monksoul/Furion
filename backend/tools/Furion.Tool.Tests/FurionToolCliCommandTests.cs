// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Diagnose;
using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Furion.Tool.Tests;

/// <summary>
/// furion 命令行子命令测试
/// </summary>
/// <remarks>
/// restart 覆盖 202/401/503。
/// new 与 diagnose 覆盖真实模板和管理面净报告。
/// 错误码、上传路径用例与替身见 <c>FurionToolCliCommandTests.Errors.cs</c>。
/// </remarks>
[NotInParallel]
public sealed partial class FurionToolCliCommandTests
{
    /// <summary>
    /// 验证仓库根定位优先取含 .git 的目录
    /// </summary>
    /// <remarks>
    /// backend 目录本身也有 Furion.sln，不能把它当成仓库根，否则本地模板包会被找错位置。
    /// </remarks>
    [Test]
    public async Task FindRepositoryRoot_PrefersGitDirectory_OverInnerSolution()
    {
        var outer = Path.Combine(Path.GetTempPath(), "furion-root-probe-" + Guid.NewGuid().ToString("N"));
        var inner = Path.Combine(outer, "backend");
        Directory.CreateDirectory(Path.Combine(outer, ".git"));
        Directory.CreateDirectory(inner);
        await File.WriteAllTextAsync(Path.Combine(inner, "Furion.sln"), string.Empty);
        var previous = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = inner;
            var root = NewCommand.FindRepositoryRoot();
            await Assert.That(root?.FullName).IsEqualTo(outer);
        }
        finally
        {
            Environment.CurrentDirectory = previous;
            try { Directory.Delete(outer, recursive: true); } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }
    }

    /// <summary>
    /// 验证每个子命令帮助里的退出码说明来自同一注册表
    /// </summary>
    [Test]
    public async Task Help_EachSubcommand_ExitCodeSentence_MatchesRegistry()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        var commands = new (string Name, Func<Task<int>> Run)[]
        {
            ("pack", () => PackCommand.RunAsync(["--help"])),
            ("schema", () => PackCommand.RunSchemaAsync(["--help"])),
            ("new", () => NewCommand.RunAsync(["--help"])),
            ("install", () => PluginCommand.RunInstallAsync(["--help"])),
            ("restart", () => RestartCommand.RunAsync(["--help"])),
            ("bootstrap", () => BootstrapCommand.RunAsync(["--help"])),
            ("diagnose", () => DiagnoseCommand.RunAsync(["--help"]))
        };

        foreach (var (name, run) in commands)
        {
            var originalOut = Console.Out;
            using var writer = new StringWriter();
            Console.SetOut(writer);
            try
            {
                _ = await run();
            }
            finally
            {
                Console.SetOut(originalOut);
            }

            var output = writer.ToString();
            foreach (var line in CliExitCodes.DescribeAll())
            {
                await Assert.That(output).Contains(line).Because($"{name} --help must print the registry line '{line}'.");
            }
        }
    }

    /// <summary>
    /// 验证 new 运行子进程时取消会终止子进程树
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Extended)]
    public async Task New_CancelDuringTemplateInstall_CancelsChildProcess(CancellationToken cancellationToken)
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        var marker = Path.Combine(Path.GetTempPath(), "furion-new-cancel-" + Guid.NewGuid().ToString("N") + ".txt");
        using var cancellation = new CancellationTokenSource();
        var previous = CliAmbient.CancellationToken;
        CliAmbient.CancellationToken = cancellation.Token;
        try
        {
            var (fileName, arguments) = OperatingSystem.IsWindows()
                ? ("cmd", new[] { "/c", $"ping 127.0.0.1 -n 3 >nul & echo done>\"{marker}\"" })
                : ("sh", new[] { "-c", $"sleep 2; echo done > \"{marker}\"" });
            var running = NewCommand.RunProcessAsync(fileName, arguments, capture: false);
            await Task.Delay(200, cancellationToken);
            cancellation.Cancel();

            var canceled = false;
            try
            {
                await running;
            }
            catch (OperationCanceledException)
            {
                canceled = true;
            }

            await Assert.That(canceled).IsTrue().Because("user cancellation must surface as OperationCanceledException.");
            await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken); // furion-wait-discipline-ignore: window in which the cancelled child process tree would have run its trailing marker command, before asserting the marker was never written | 为何有界: 3 秒观察窗上界，取消与进程树终止已在前面断言
            await Assert.That(File.Exists(marker)).IsFalse().Because("the child process tree must be terminated, so its trailing marker command never runs.");
        }
        finally
        {
            CliAmbient.CancellationToken = previous;
            if (File.Exists(marker))
            {
                File.Delete(marker);
            }
        }
    }

    /// <summary>
    /// 验证工具运行时声明 ASP.NET Core 共享框架
    /// </summary>
    /// <remarks>
    /// 运行时配置必须声明 Microsoft.AspNetCore.App。
    /// </remarks>
    [Test]
    public async Task ToolRuntime_DeclaresAspNetCoreSharedFramework()
    {
        var root = FindBackendRoot();
        var (configuration, targetFramework) = ResolveBuildFlavor();
        var runtimeConfig = Path.Combine(root, "tools", "Furion.Tool", "bin", configuration, targetFramework, "Furion.Tool.runtimeconfig.json");
        await Assert.That(File.Exists(runtimeConfig)).IsTrue().Because($"the tool runtime config must exist at {runtimeConfig}; build backend/tools/Furion.Tool in the {configuration} configuration first");
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(runtimeConfig));
        var frameworks = document.RootElement.GetProperty("runtimeOptions").GetProperty("frameworks")
            .EnumerateArray()
            .Select(static framework => framework.GetProperty("name").GetString())
            .ToArray();
        await Assert.That(frameworks).Contains("Microsoft.AspNetCore.App");
    }

    /// <summary>
    /// 验证重启受理返回成功并带上 Bearer 令牌
    /// </summary>
    [Test]
    public async Task Restart_Accepted_ReturnsSuccess()
    {
        using var server = FakeServer.Start(202, "accepted");
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);

        var exitCode = await RestartCommand.RunAsync(["--http", server.BaseUrl, "--token", "secret-token"]);

        await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success);
        await Assert.That(server.LastAuthorization).IsEqualTo("Bearer secret-token");
    }

    /// <summary>
    /// 验证重启被拒绝返回内部错误
    /// </summary>
    [Test]
    public async Task Restart_Unauthorized_ReturnsHostRejected()
    {
        using var server = FakeServer.Start(401, "unauthorized");
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);

        await Assert.That(await RestartCommand.RunAsync(["--http", server.BaseUrl])).IsEqualTo(CliExitCodes.HostRejected);
    }

    /// <summary>
    /// 验证宿主无法启动新实例返回内部错误
    /// </summary>
    [Test]
    public async Task Restart_Unavailable_ReturnsInternalError()
    {
        using var server = FakeServer.Start(503, "cannot spawn");
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);

        await Assert.That(await RestartCommand.RunAsync(["--http", server.BaseUrl])).IsEqualTo(CliExitCodes.InternalError);
    }

    /// <summary>
    /// 管理面不可达时输出里带上实际访问的地址与端口提示
    /// </summary>
    /// <remarks>
    /// 包文件必须存在，否则命令在本地就失败。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Plugin_Unreachable_ReportsEndpointAndHint(CancellationToken cancellationToken)
    {
        var packagePath = Path.Combine(Path.GetTempPath(), "furion-cli-probe-" + Guid.NewGuid().ToString("N") + ".fpkg");
        await File.WriteAllBytesAsync(packagePath, [0x1, 0x2, 0x3], cancellationToken);

        try
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            var port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            var baseUrl = $"http://127.0.0.1:{port}/furion";
            CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);

            var originalError = Console.Error;
            using var writer = new StringWriter();
            Console.SetError(writer);
            int exitCode;
            try
            {
                exitCode = await PluginCommand.RunInstallAsync([packagePath, "--http", baseUrl]);
            }
            finally
            {
                Console.SetError(originalError);
            }

            var output = writer.ToString();
            await Assert.That(exitCode).IsEqualTo(CliExitCodes.IOError);
            await Assert.That(output).Contains("cli.management_unreachable");
            await Assert.That(output).Contains(baseUrl);
            await Assert.That(output).Contains("Check --http");
        }
        finally
        {
            File.Delete(packagePath);
        }
    }

    /// <summary>
    /// 验证安装被宿主拒绝时返回独立退出码 7
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_Unauthorized_Exits7(CancellationToken cancellationToken)
    {
        var packagePath = Path.Combine(Path.GetTempPath(), "furion-cli-unauthorized-" + Guid.NewGuid().ToString("N") + ".fpkg");
        await File.WriteAllBytesAsync(packagePath, [0x1, 0x2, 0x3], cancellationToken);
        try
        {
            using var server = FakeServer.Start(401, "unauthorized");
            CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);

            var exitCode = await PluginCommand.RunInstallAsync([packagePath, "--http", server.BaseUrl]);

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.HostRejected);
        }
        finally
        {
            File.Delete(packagePath);
        }
    }

    /// <summary>
    /// 验证安装成功时向管理面发送 POST /plugins 并携带包内容
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_Success_SendsPostToPlugins(CancellationToken cancellationToken)
    {
        var packagePath = Path.Combine(Path.GetTempPath(), "furion-cli-install-" + Guid.NewGuid().ToString("N") + ".fpkg");
        await File.WriteAllBytesAsync(packagePath, [0x1, 0x2, 0x3], cancellationToken);
        try
        {
            using var server = FakeServer.Start(200, """{"plugins":["demo"]}""");
            CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);

            var exitCode = await PluginCommand.RunInstallAsync([packagePath, "--http", server.BaseUrl]);

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success);
            await Assert.That(server.LastMethod).IsEqualTo("POST");
            await Assert.That(server.LastPath).IsEqualTo("/plugins");
            await Assert.That(server.LastQuery).Contains("approve=false");
            await Assert.That(server.LastContentLength).IsGreaterThan(0);
        }
        finally
        {
            File.Delete(packagePath);
        }
    }

    /// <summary>
    /// 验证卸载成功时向管理面发送 DELETE /plugins/{id}
    /// </summary>
    [Test]
    public async Task Uninstall_Success_SendsDelete()
    {
        using var server = FakeServer.Start(200, """{"plugins":[]}""");
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);

        var exitCode = await PluginCommand.RunUninstallAsync(["demo", "--http", server.BaseUrl]);

        await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success);
        await Assert.That(server.LastMethod).IsEqualTo("DELETE");
        await Assert.That(server.LastPath).IsEqualTo("/plugins/demo");
    }

    /// <summary>
    /// 验证卸载默认保留数据，只有 --remove-data 才要求删除数据目录
    /// </summary>
    [Test]
    public async Task Uninstall_RemoveDataFlag_SelectsKeepOrDelete()
    {
        var originalOut = Console.Out;
        using var writer = new StringWriter();
        try
        {
            CliAmbient.Globals = new CliGlobals(false, CliVerbosity.Normal, false);
            Console.SetOut(writer);

            var keepExitCode = await PluginCommand.RunUninstallAsync(["demo", "--http", "http://127.0.0.1:1", "--dry-run"]);
            var deleteExitCode = await PluginCommand.RunUninstallAsync(["demo", "--http", "http://127.0.0.1:1", "--dry-run", "--remove-data"]);

            await Assert.That(keepExitCode).IsEqualTo(CliExitCodes.Success);
            await Assert.That(deleteExitCode).IsEqualTo(CliExitCodes.Success);
        }
        finally
        {
            Console.SetOut(originalOut);
            CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        }

        var lines = writer.ToString().Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        await Assert.That(Array.Find(lines, line => line.Contains("removeData=false", StringComparison.Ordinal))).IsNotNull()
            .Because("uninstall without --remove-data must ask the host to keep the plugin data");
        await Assert.That(Array.Find(lines, line => line.Contains("removeData=true", StringComparison.Ordinal))).IsNotNull()
            .Because("--remove-data must ask the host to delete the plugin data");
    }

    /// <summary>
    /// 验证启用成功时向管理面发送 POST /plugins/{id}/enable
    /// </summary>
    [Test]
    public async Task Enable_Success_SendsPostToEnable()
    {
        using var server = FakeServer.Start(200, """{"plugins":["demo"]}""");
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);

        var exitCode = await PluginCommand.RunEnableAsync(["demo", "--http", server.BaseUrl]);

        await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success);
        await Assert.That(server.LastMethod).IsEqualTo("POST");
        await Assert.That(server.LastPath).IsEqualTo("/plugins/demo/enable");
    }

    /// <summary>
    /// 验证禁用成功时向管理面发送 POST /plugins/{id}/disable
    /// </summary>
    [Test]
    public async Task Disable_Success_SendsPostToDisable()
    {
        using var server = FakeServer.Start(200, """{"plugins":[]}""");
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);

        var exitCode = await PluginCommand.RunDisableAsync(["demo", "--http", server.BaseUrl]);

        await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success);
        await Assert.That(server.LastMethod).IsEqualTo("POST");
        await Assert.That(server.LastPath).IsEqualTo("/plugins/demo/disable");
    }

    /// <summary>
    /// 验证重载成功时向管理面发送 POST /plugins/{id}/reload
    /// </summary>
    [Test]
    public async Task Reload_Success_SendsPostToReload()
    {
        using var server = FakeServer.Start(200, """{"plugins":["demo"]}""");
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);

        var exitCode = await PluginCommand.RunReloadAsync(["demo", "--http", server.BaseUrl]);

        await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success);
        await Assert.That(server.LastMethod).IsEqualTo("POST");
        await Assert.That(server.LastPath).IsEqualTo("/plugins/demo/reload");
    }

    /// <summary>
    /// 验证升级成功时向管理面发送 POST /plugins/upgrade 并携带包内容
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Upgrade_Success_SendsPostToUpgrade(CancellationToken cancellationToken)
    {
        var packagePath = Path.Combine(Path.GetTempPath(), "furion-cli-upgrade-" + Guid.NewGuid().ToString("N") + ".fpkg");
        await File.WriteAllBytesAsync(packagePath, [0x1, 0x2, 0x3], cancellationToken);
        try
        {
            using var server = FakeServer.Start(200, """{"plugins":["demo"]}""");
            CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);

            var exitCode = await PluginCommand.RunUpgradeAsync([packagePath, "--http", server.BaseUrl]);

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success);
            await Assert.That(server.LastMethod).IsEqualTo("POST");
            await Assert.That(server.LastPath).IsEqualTo("/plugins/upgrade");
            await Assert.That(server.LastQuery).Contains("allowDowngrade=false");
            await Assert.That(server.LastContentLength).IsGreaterThan(0);
        }
        finally
        {
            File.Delete(packagePath);
        }
    }

    /// <summary>
    /// 验证 schema 子命令把清单 Schema 写到指定文件
    /// </summary>
    [Test]
    public async Task Schema_WritesManifestSchemaToFile()
    {
        var path = Path.Combine(Path.GetTempPath(), "furion-schema-" + Guid.NewGuid().ToString("N") + ".json");
        try
        {
            var exitCode = await PackCommand.RunSchemaAsync([path]);

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success);
            await Assert.That(File.Exists(path)).IsTrue();
            var text = await File.ReadAllTextAsync(path);
            await Assert.That(text).Contains("https://furion.net/schemas/furion-plugin.schema.json");
            await Assert.That(text).Contains("\"targetFurionVersion\"");
            await Assert.That(text).Contains("\"cachePolicy\"");
            await Assert.That(text).Contains("\"no-store\"");
        }
        finally
        {
            File.Delete(path);
        }
    }

    /// <summary>
    /// 验证带私钥打包会写入签名而不是静默按未签名处理
    /// </summary>
    [Test]
    public async Task Pack_WithSigningKey_ReportsSigned()
    {
        using var staging = CreateStagingCopy(static _ => { });
        using var rsa = RSA.Create(2048);
        var keyPath = Path.Combine(Path.GetTempPath(), "furion-signing-" + Guid.NewGuid().ToString("N") + ".pem");
        var outputPath = Path.Combine(Path.GetTempPath(), "furion-signed-" + Guid.NewGuid().ToString("N") + ".fpkg");
        await File.WriteAllTextAsync(keyPath, rsa.ExportPkcs8PrivateKeyPem());
        try
        {
            var (exitCode, output) = await RunPackAsync(staging.Source, outputPath, "--key-file", keyPath, "--signer", "B11 Test <b11@example.com>");

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success);
            await Assert.That(File.Exists(outputPath)).IsTrue();
            await Assert.That(output).Contains("Signed");
        }
        finally
        {
            File.Delete(keyPath);
            File.Delete(outputPath);
        }
    }

    /// <summary>
    /// 验证管理面净报告返回成功
    /// </summary>
    [Test]
    public async Task Diagnose_HttpOnlyCleanReport_ReturnsSuccess()
    {
        using var server = FakeServer.Start(200, "[]");
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);

        await Assert.That(await DiagnoseCommand.RunAsync(["--http-only", "--http", server.BaseUrl])).IsEqualTo(CliExitCodes.Success);
    }

    /// <summary>
    /// 验证管理面不可达时诊断按工具错误退出而不是发现问题
    /// </summary>
    [Test]
    public async Task Diagnose_MissingManagementEndpoint_DoesNotExit6()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);

        var exitCode = await DiagnoseCommand.RunAsync(["--http-only", "--http", "http://127.0.0.1:1"]);

        await Assert.That(exitCode).IsEqualTo(CliExitCodes.InternalError);
    }

    /// <summary>
    /// 验证 new 拒绝多余位置参数与未知插件形态
    /// </summary>
    [Test]
    public async Task New_InvalidArguments_ReturnUsageError()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);

        await Assert.That(await NewCommand.RunAsync(["Acme.A", "Acme.B"])).IsEqualTo(CliExitCodes.UsageError);
        await Assert.That(await NewCommand.RunAsync(["Acme.A", "--shape", "bogus"])).IsEqualTo(CliExitCodes.UsageError);
        await Assert.That(await NewCommand.RunAsync(["Acme.A", "--views", "Unknown"])).IsEqualTo(CliExitCodes.UsageError);
    }

    /// <summary>
    /// 验证 new 用真实模板生成工程
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Extended)]
    public async Task New_InstallsTemplateAndGeneratesProject(CancellationToken cancellationToken)
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        var root = FindBackendRoot();
        var packageDirectory = Directory.CreateTempSubdirectory("furion-plugin-template-pack-");
        var outputDirectory = Directory.CreateTempSubdirectory("furion-new-plugin-");
        var previousCliHome = Environment.GetEnvironmentVariable("DOTNET_CLI_HOME");
        var isolatedCliHome = Directory.CreateTempSubdirectory("furion-new-cli-home-");
        Environment.SetEnvironmentVariable("DOTNET_CLI_HOME", isolatedCliHome.FullName);
        try
        {
            var pack = await RunProcessAsync("dotnet", ["pack", Path.Combine(root, "templates", "Furion.Plugin.Template", "Furion.Plugin.Template.csproj"), "-c", "Release", "-o", packageDirectory.FullName], root, cancellationToken);
            await Assert.That(pack.ExitCode).IsEqualTo(0);
            var package = (await Assert.That(Directory.GetFiles(packageDirectory.FullName, "Furion.Plugin.Template.*.nupkg")).HasSingleItem())!;
            var install = await RunProcessAsync("dotnet", ["new", "install", package, "--force"], root, cancellationToken);
            await Assert.That(install.ExitCode).IsEqualTo(0);
            var templatesBefore = await RunProcessAsync("dotnet", ["new", "list", "furion-plugin"], root, cancellationToken);

            var exitCode = await NewCommand.RunAsync(["Acme.Plugin", "-o", outputDirectory.FullName]);

            await Assert.That(exitCode).IsEqualTo(0);
            await Assert.That(Directory.GetFiles(outputDirectory.FullName, "*.csproj", SearchOption.AllDirectories)).IsNotEmpty();
            var templatesAfter = await RunProcessAsync("dotnet", ["new", "list", "furion-plugin"], root, cancellationToken);
            await Assert.That(templatesAfter.Output).IsEqualTo(templatesBefore.Output);

            var rootOutput = Directory.CreateTempSubdirectory("furion-new-root-plugin-");
            try
            {
                var rootExit = await NewCommand.RunAsync(["Acme.Root", "-o", rootOutput.FullName, "--views", "Root"]);

                await Assert.That(rootExit).IsEqualTo(0);
                var manifest = (await Assert.That(Directory.GetFiles(rootOutput.FullName, "furion-plugin.json", SearchOption.AllDirectories)).HasSingleItem())!;
                await Assert.That(await File.ReadAllTextAsync(manifest, cancellationToken)).Contains("\"mountAt\": \"root\"");
            }
            finally
            {
                rootOutput.Delete(recursive: true);
            }

            var defaultOutput = Directory.CreateTempSubdirectory("furion-new-default-plugin-");
            try
            {
                var defaultExit = await NewCommand.RunAsync(["Furion.MyPlugin", "-o", defaultOutput.FullName]);

                await Assert.That(defaultExit).IsEqualTo(0);
                var manifest = (await Assert.That(Directory.GetFiles(defaultOutput.FullName, "furion-plugin.json", SearchOption.AllDirectories)).HasSingleItem())!;
                await Assert.That(await File.ReadAllTextAsync(manifest, cancellationToken)).Contains("\"id\": \"my-plugin\"");
            }
            finally
            {
                defaultOutput.Delete(recursive: true);
            }

            var frontendOutput = Directory.CreateTempSubdirectory("furion-new-frontend-plugin-");
            try
            {
                var frontendExit = await NewCommand.RunAsync(["Acme.Ui", "-o", frontendOutput.FullName, "--shape", "frontend",
                    "--plugin-id", "acme-ui", "--author", "Acme", "--company", "Acme Ltd", "--license", "Apache-2.0"]);

                await Assert.That(frontendExit).IsEqualTo(0);
                await Assert.That(Directory.GetFiles(frontendOutput.FullName, "*.csproj", SearchOption.AllDirectories)).IsEmpty();
                var manifest = (await Assert.That(Directory.GetFiles(frontendOutput.FullName, "furion-plugin.json", SearchOption.AllDirectories)).HasSingleItem())!;
                var manifestText = await File.ReadAllTextAsync(manifest, cancellationToken);
                await Assert.That(manifestText).Contains("\"id\": \"acme-ui\"");
                await Assert.That(manifestText).Contains("\"shape\": \"frontend\"");
                await Assert.That(manifestText).Contains("\"author\": \"Acme\"");
                await Assert.That(manifestText).Contains("\"company\": \"Acme Ltd\"");
                await Assert.That(manifestText).Contains("\"license\": \"Apache-2.0\"");
            }
            finally
            {
                frontendOutput.Delete(recursive: true);
            }
        }
        finally
        {
            _ = await RunProcessAsync("dotnet", ["new", "uninstall", "Furion.Plugin.Template"], root, cancellationToken);
            Environment.SetEnvironmentVariable("DOTNET_CLI_HOME", previousCliHome);
            isolatedCliHome.Delete(recursive: true);
            packageDirectory.Delete(recursive: true);
            outputDirectory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 验证声明比工具更新的目标 Furion 版本时打包被拒绝
    /// </summary>
    [Test]
    public async Task Pack_TargetFurionNewerThanTool_Fails()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        using var staging = CreateStagingCopy(manifest => manifest["targetFurionVersion"] = "7.0.0");
        var outputDirectory = Directory.CreateTempSubdirectory("furion-pack-newer-");
        try
        {
            var (exitCode, error) = await RunPackAsync(staging.Source, Path.Combine(outputDirectory.FullName, string.Concat("plugin", ".", "fpkg")));

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.PackValidationError);
            await Assert.That(error).Contains("targetFurionVersion");
        }
        finally
        {
            outputDirectory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 验证清单声明的端点静态文件不在包内时打包被拒绝
    /// </summary>
    [Test]
    public async Task Pack_EndpointFileMissing_Fails()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        using var staging = CreateStagingCopy(manifest =>
        {
            var endpoints = new JsonArray
            {
                new JsonObject
                {
                    ["method"] = "GET",
                    ["path"] = "/asset",
                    ["file"] = "missing.txt",
                    ["anonymous"] = true
                }
            };
            manifest["endpoints"] = endpoints;
        });
        var outputDirectory = Directory.CreateTempSubdirectory("furion-pack-endpoint-");
        try
        {
            var (exitCode, error) = await RunPackAsync(staging.Source, Path.Combine(outputDirectory.FullName, string.Concat("plugin", ".", "fpkg")));

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.PackValidationError);
            await Assert.That(error).Contains("missing.txt");
        }
        finally
        {
            outputDirectory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 验证声明端点接受域的清单可以正常打包
    /// </summary>
    [Test]
    public async Task Pack_EndpointRealms_Succeeds()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        using var staging = CreateStagingCopy(manifest =>
        {
            manifest["endpoints"] = new JsonArray
            {
                new JsonObject
                {
                    ["method"] = "GET",
                    ["path"] = "/items",
                    ["text"] = "ok",
                    ["permission"] = "items.read",
                    ["realms"] = new JsonArray("self", "partner-plugin")
                }
            };
        });
        var outputDirectory = Directory.CreateTempSubdirectory("furion-pack-realms-");
        try
        {
            var (exitCode, _) = await RunPackAsync(staging.Source, Path.Combine(outputDirectory.FullName, string.Concat("plugin", ".", "fpkg")));

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success);
        }
        finally
        {
            outputDirectory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 验证包内出现 runtimes 目录时给出卸载风险告警而不是静默通过
    /// </summary>
    [Test]
    public async Task Pack_RuntimesFolder_Warns()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        using var staging = CreateStagingCopy(_ => { }, extraFile: Path.Combine("runtimes", "win-x64", "native", "probe.so"), extraContent: [0x7F, 0x45, 0x4C, 0x46]);
        var outputDirectory = Directory.CreateTempSubdirectory("furion-pack-runtimes-");
        try
        {
            var (exitCode, output) = await RunPackAsync(staging.Source, Path.Combine(outputDirectory.FullName, string.Concat("plugin", ".", "fpkg")));

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success);
            await Assert.That(output).Contains("runtimes/");
        }
        finally
        {
            outputDirectory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 复制打包用的插件暂存目录，可顺带改动清单与追加文件
    /// </summary>
    /// <param name="mutateManifest">改动清单的回调</param>
    /// <param name="extraFile">额外写入的相对路径，可空</param>
    /// <param name="extraContent">额外文件内容，可空</param>
    /// <param name="stagingFolder">暂存目录名，默认 contract-provider</param>
    /// <returns>可释放的暂存副本</returns>
    private static StagingCopy CreateStagingCopy(Action<JsonObject> mutateManifest, string? extraFile = null, byte[]? extraContent = null, string stagingFolder = "contract-provider")
    {
        var root = FindBackendRoot();
        var (configuration, targetFramework) = ResolveBuildFlavor();
        var source = Path.Combine(root, "tests", "Furion.Tests", "bin", configuration, targetFramework, "_plugin-staging", stagingFolder);
        if (!Directory.Exists(source))
        {
            throw new InvalidOperationException($"The plugin staging directory '{source}' does not exist; build backend/tests/Furion.Tests in the {configuration} configuration first.");
        }
        var stagingRoot = Path.Combine(Path.GetTempPath(), "furion-pack-staging-" + Guid.NewGuid().ToString("N"), "_plugin-staging", stagingFolder);
        Directory.CreateDirectory(stagingRoot);
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            var target = Path.Combine(stagingRoot, Path.GetRelativePath(source, file));
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(file, target);
        }

        var manifestPath = Path.Combine(stagingRoot, "furion-plugin.json");
        var manifest = JsonNode.Parse(File.ReadAllText(manifestPath))!.AsObject();
        mutateManifest(manifest);
        File.WriteAllText(manifestPath, manifest.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));

        if (!string.IsNullOrEmpty(extraFile))
        {
            var extraPath = Path.Combine(stagingRoot, extraFile);
            Directory.CreateDirectory(Path.GetDirectoryName(extraPath)!);
            File.WriteAllBytes(extraPath, extraContent ?? [0x0]);
        }

        return new StagingCopy(stagingRoot, Path.GetDirectoryName(Path.GetDirectoryName(stagingRoot)!)!);
    }

    /// <summary>
    /// 运行打包命令并同时收集标准输出与标准错误
    /// </summary>
    /// <param name="source">暂存目录</param>
    /// <param name="output">输出目录</param>
    /// <param name="extraArguments">额外传给 pack 的参数</param>
    /// <returns>退出码与合并输出</returns>
    private static async Task<(int ExitCode, string Output)> RunPackAsync(string source, string output, params string[] extraArguments)
    {
        var originalOut = Console.Out;
        var originalError = Console.Error;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        Console.SetError(writer);
        try
        {
            var arguments = new List<string> { "-s", source, "-o", output };
            arguments.AddRange(extraArguments);
            var exitCode = await PackCommand.RunAsync([.. arguments]);
            return (exitCode, writer.ToString());
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
        }
    }

    /// <summary>
    /// 打包暂存副本，释放时删除整棵临时树
    /// </summary>
    /// <param name="source">插件暂存目录</param>
    /// <param name="root">临时树根目录</param>
    private sealed class StagingCopy(string source, string root) : IDisposable
    {
        /// <summary>
        /// 插件暂存目录
        /// </summary>
        public string Source { get; } = source;

        /// <inheritdoc />
        public void Dispose()
        {
            if (Directory.Exists(root))
            {
                Directory.Delete(root, recursive: true);
            }
        }
    }

    /// <summary>
    /// 验证插件详情读取失败时登记证据缺口，而不是静默当作没有异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Diagnose_PluginDetailUnread_ReportsEvidenceGap(CancellationToken cancellationToken)
    {
        using var listener = new HttpListener();
        var port = GetFreePort();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        var serving = ServeDiagnoseEndpointsAsync(listener, cancellationToken);
        try
        {
            var findings = await FurionResidueDumper.TryFetchManagementFindingsAsync($"http://127.0.0.1:{port}", null, "probe", cancellationToken);

            var gap = (await Assert.That(findings).HasSingleItem(finding => string.Equals(finding.Target, "/plugins/probe", StringComparison.Ordinal)))!;
            await Assert.That(gap.Code).IsEqualTo(FurionDiagnoseCodes.ManagementUnreachable);
            await Assert.That(gap.Message).Contains("500");
        }
        finally
        {
            listener.Stop();
            await serving;
        }
    }

    /// <summary>
    /// 取一个空闲端口
    /// </summary>
    /// <returns>可用端口</returns>
    private static int GetFreePort()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    /// <summary>
    /// 为诊断命令提供管理面替身，插件详情端点固定返回 500
    /// </summary>
    /// <param name="listener">监听器</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task ServeDiagnoseEndpointsAsync(HttpListener listener, CancellationToken cancellationToken)
    {
        while (listener.IsListening)
        {
            HttpListenerContext context;
            try
            {
                context = await listener.GetContextAsync();
            }
            catch (HttpListenerException)
            {
                return;
            }
            catch (ObjectDisposedException)
            {
                return;
            }

            var path = context.Request.Url!.AbsolutePath;
            var (status, body) = path switch
            {
                "/plugins" => (200, "[]"),
                "/plugins/residue" => (200, "[]"),
                "/plugins/pending-restarts" => (200, "[]"),
                _ => (500, "{}")
            };
            context.Response.StatusCode = status;
            context.Response.ContentType = "application/json";
            var bytes = Encoding.UTF8.GetBytes(body);
            await context.Response.OutputStream.WriteAsync(bytes, cancellationToken);
            context.Response.Close();
        }
    }

    /// <summary>
    /// 验证输出路径不可写时按 IO 失败返回 5，而不是内部错误 1
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Pack_UnwritableOutput_ReturnsIOError(CancellationToken cancellationToken)
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        using var staging = CreateStagingCopy(_ => { });
        var blockingFile = Path.Combine(Path.GetTempPath(), "furion-pack-blocker-" + Guid.NewGuid().ToString("N"));
        await File.WriteAllTextAsync(blockingFile, "blocker", cancellationToken);
        try
        {
            var output = Path.Combine(blockingFile, "nested", string.Concat("plugin", ".", "fpkg"));

            var (exitCode, _) = await RunPackAsync(staging.Source, output);

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.IOError);
        }
        finally
        {
            File.Delete(blockingFile);
        }
    }

    /// <summary>
    /// 验证标准错误写满管道时不会死锁
    /// </summary>
    /// <remarks>
    /// 验证子进程同时写满 stdout 与 stderr 时仍能读完。
    /// 两个输出流并发读取，取消时终止整棵进程树。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ProcessRunner_HandlesLargeStandardError(CancellationToken cancellationToken)
    {
        var (fileName, arguments) = OperatingSystem.IsWindows()
            ? ("cmd", new[] { "/c", "for /L %i in (1,1,20000) do @echo padding-line-%i 1>&2" })
            : ("sh", new[] { "-c", "i=0; while [ $i -lt 20000 ]; do echo padding-line-$i >&2; i=$((i+1)); done" });

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(60));
        var result = await RunProcessAsync(fileName, arguments, Directory.GetCurrentDirectory(), timeout.Token);

        await Assert.That(result.ExitCode).IsEqualTo(0);
        await Assert.That(result.Output).Contains("padding-line-1");
        await Assert.That(result.Output.Length).IsGreaterThan(100_000)
            .Because("the full standard error stream must be captured instead of deadlocking on a full pipe.");
    }

    /// <summary>
    /// 运行外部进程并收集输出
    /// </summary>
    /// <remarks>
    /// 两个输出流并发读取。
    /// 先读一个流会让另一个流写满管道，进程相互等待。
    /// </remarks>
    /// <param name="fileName">可执行文件</param>
    /// <param name="arguments">参数</param>
    /// <param name="workingDirectory">工作目录</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>退出码与输出</returns>
    private static async Task<(int ExitCode, string Output)> RunProcessAsync(string fileName, string[] arguments, string workingDirectory, CancellationToken cancellationToken)
    {
        var startInfo = new ProcessStartInfo(fileName)
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        var result = await Process.RunAndCaptureTextAsync(startInfo, cancellationToken);
        return (result.ExitStatus.ExitCode, result.StandardOutput + result.StandardError);
    }
}
