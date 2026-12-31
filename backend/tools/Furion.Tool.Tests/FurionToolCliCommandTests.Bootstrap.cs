// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Furion.Tool.Tests;

/// <summary>
/// 插件源安装与首次引导命令测试
/// </summary>
public sealed partial class FurionToolCliCommandTests
{
    /// <summary>
    /// 验证 bootstrap 从本地源下载插件到 furion-bundled 目录
    /// </summary>
    [Test]
    public async Task Bootstrap_LocalFeed_WritesBundledPackage()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        using var staging = CreateStagingCopy(static _ => { });
        var feedDirectory = Directory.CreateTempSubdirectory("furion-bootstrap-feed-");
        var outputDirectory = Directory.CreateTempSubdirectory("furion-bootstrap-output-");
        try
        {
            var packagePath = Path.Combine(feedDirectory.FullName, "contract-provider.fpkg");
            var (packExit, packOutput) = await RunPackAsync(staging.Source, packagePath);
            await Assert.That(packExit).IsEqualTo(CliExitCodes.Success).Because(packOutput);

            var (exitCode, output) = await RunCommandCapturingAsync(() => BootstrapCommand.RunAsync(
                ["--output", outputDirectory.FullName, "--source", feedDirectory.FullName, "--plugin", "contract-provider"]));

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success).Because(output);
            var bundled = Path.Combine(outputDirectory.FullName, "furion-bundled", "contract-provider.fpkg");
            await Assert.That(File.Exists(bundled)).IsTrue()
                .Because("bootstrap must write each selected package into furion-bundled.");
            await Assert.That(File.ReadAllBytes(bundled).SequenceEqual(File.ReadAllBytes(packagePath))).IsTrue()
                .Because("bootstrap must copy the exact package bytes from the feed.");

            using var document = JsonDocument.Parse(output.Trim());
            var data = document.RootElement.GetProperty("data");
            await Assert.That(data.GetProperty("bundledDirectory").GetString()).IsEqualTo(Path.Combine(outputDirectory.FullName, "furion-bundled"));
            await Assert.That(data.GetProperty("packages")[0].GetProperty("pluginId").GetString()).IsEqualTo("contract-provider");
        }
        finally
        {
            feedDirectory.Delete(recursive: true);
            outputDirectory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 验证 bootstrap --bundled 把插件写入自定义随宿主分发目录
    /// </summary>
    [Test]
    public async Task Bootstrap_BundledDirectory_WritesCustomDirectory()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        using var staging = CreateStagingCopy(static _ => { });
        var feedDirectory = Directory.CreateTempSubdirectory("furion-bootstrap-custom-feed-");
        var rootDirectory = Directory.CreateTempSubdirectory("furion-bootstrap-custom-root-");
        var bundledDirectory = Path.Combine(rootDirectory.FullName, "custom-bundled");
        try
        {
            var packagePath = Path.Combine(feedDirectory.FullName, "contract-provider.fpkg");
            var (packExit, packOutput) = await RunPackAsync(staging.Source, packagePath);
            await Assert.That(packExit).IsEqualTo(CliExitCodes.Success).Because(packOutput);

            var (exitCode, output) = await RunCommandCapturingAsync(() => BootstrapCommand.RunAsync(
                ["--bundled", bundledDirectory, "--source", feedDirectory.FullName, "--plugin", "contract-provider"]));

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success).Because(output);
            await Assert.That(File.Exists(Path.Combine(bundledDirectory, "contract-provider.fpkg"))).IsTrue()
                .Because("--bundled must write packages directly into the directory matching Furion:PluginHost:BundledDirectory.");
            await Assert.That(Directory.Exists(Path.Combine(bundledDirectory, "furion-bundled"))).IsFalse();

            using var document = JsonDocument.Parse(output.Trim());
            var data = document.RootElement.GetProperty("data");
            await Assert.That(data.GetProperty("bundledDirectory").GetString()).IsEqualTo(bundledDirectory);
            await Assert.That(data.GetProperty("output").ValueKind).IsEqualTo(JsonValueKind.Null);
        }
        finally
        {
            feedDirectory.Delete(recursive: true);
            rootDirectory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 验证 bootstrap 同时传 --output 与 --bundled 时按用法错误拒绝
    /// </summary>
    [Test]
    public async Task Bootstrap_OutputAndBundledTogether_IsRejected()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        var outputDirectory = Directory.CreateTempSubdirectory("furion-bootstrap-conflict-");
        try
        {
            var (exitCode, error) = await RunCommandCapturingErrorAsync(() => BootstrapCommand.RunAsync(
                ["--output", outputDirectory.FullName, "--bundled", Path.Combine(outputDirectory.FullName, "custom"), "--plugin", "contract-provider"]));

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.UsageError);
            await Assert.That(ParseFailure(error.Trim()).Code).IsEqualTo(CliErrorCodes.Usage);
        }
        finally
        {
            outputDirectory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 验证 bootstrap 找不到插件时返回包不存在错误码
    /// </summary>
    [Test]
    public async Task Bootstrap_UnknownPlugin_ReportsPackageNotFound()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        var feedDirectory = Directory.CreateTempSubdirectory("furion-bootstrap-empty-feed-");
        var outputDirectory = Directory.CreateTempSubdirectory("furion-bootstrap-output-");
        try
        {
            var (exitCode, error) = await RunCommandCapturingErrorAsync(() => BootstrapCommand.RunAsync(
                ["--output", outputDirectory.FullName, "--source", feedDirectory.FullName, "--plugin", "missing-plugin"]));

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.IOError);
            var failure = ParseFailure(error.Trim());
            await Assert.That(failure.Code).IsEqualTo(FurionDefaults.PluginFeedPackageNotFoundCode);
        }
        finally
        {
            feedDirectory.Delete(recursive: true);
            outputDirectory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 验证 install 可以从插件源直接写入自定义随宿主分发目录
    /// </summary>
    [Test]
    public async Task Install_SourceToBundled_WritesPackage()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        using var staging = CreateStagingCopy(static _ => { });
        var feedDirectory = Directory.CreateTempSubdirectory("furion-source-install-feed-");
        var outputDirectory = Directory.CreateTempSubdirectory("furion-source-install-output-");
        var bundledDirectory = Path.Combine(outputDirectory.FullName, "custom-bundled");
        try
        {
            var packagePath = Path.Combine(feedDirectory.FullName, "contract-provider.fpkg");
            var (packExit, packOutput) = await RunPackAsync(staging.Source, packagePath);
            await Assert.That(packExit).IsEqualTo(CliExitCodes.Success).Because(packOutput);

            var (exitCode, output) = await RunCommandCapturingAsync(() => PluginCommand.RunInstallAsync(
                ["contract-provider", "--source", feedDirectory.FullName, "--bundled", bundledDirectory]));

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success).Because(output);
            await Assert.That(File.Exists(Path.Combine(bundledDirectory, "contract-provider.fpkg"))).IsTrue()
                .Because("--bundled must write packages directly into the directory matching Furion:PluginHost:BundledDirectory.");
            using var document = JsonDocument.Parse(output.Trim());
            var data = document.RootElement.GetProperty("data");
            await Assert.That(data.GetProperty("plugins")[0].GetString()).IsEqualTo("contract-provider");
            await Assert.That(data.GetProperty("bundledDirectory").GetString()).IsEqualTo(bundledDirectory);
        }
        finally
        {
            feedDirectory.Delete(recursive: true);
            outputDirectory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 验证插件源安装参数缺少目标或冲突时按用法错误拒绝
    /// </summary>
    [Test]
    public async Task Install_SourceOptions_RejectMissingOrConflictingTarget()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        var (missingTargetExit, missingTargetError) = await RunCommandCapturingErrorAsync(() =>
            PluginCommand.RunInstallAsync(["contract-provider", "--source", "."]));
        await Assert.That(missingTargetExit).IsEqualTo(CliExitCodes.UsageError);
        await Assert.That(ParseFailure(missingTargetError.Trim()).Code).IsEqualTo(CliErrorCodes.Usage);

        var (conflictExit, _) = await RunCommandCapturingErrorAsync(() =>
            PluginCommand.RunInstallAsync(["contract-provider", "--source", ".", "--bundled", ".", "--http", "http://127.0.0.1:5120/furion"]));
        await Assert.That(conflictExit).IsEqualTo(CliExitCodes.UsageError);

        var (unsupportedExit, _) = await RunCommandCapturingErrorAsync(() =>
            PluginCommand.RunUninstallAsync(["contract-provider", "--source", "."]));
        await Assert.That(unsupportedExit).IsEqualTo(CliExitCodes.UsageError);
    }

    /// <summary>
    /// 验证 install --source 可从本地源安装到运行中宿主
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Extended)]
    public async Task LiveHost_InstallFromSource_InstallsPackage(CancellationToken cancellationToken)
    {
        await using var host = await RealToolHost.StartAsync(cancellationToken);
        using var package = await CreateFrontendPackageAsync(host.DataRoot, "live-source", "1.0.0", cancellationToken);
        var feedDirectory = Path.GetDirectoryName(package.Path)!;
        CliAmbient.Globals = new CliGlobals(false, CliVerbosity.Quiet, false);

        var exitCode = await PluginCommand.RunInstallAsync([
            "live-source", "--source", feedDirectory, "--http", host.ManagementBase, "--token", host.Token
        ]);

        await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success);
        await WaitPluginVersionAsync(host, "live-source", "1.0.0");
    }

    /// <summary>
    /// 验证 bootstrap 从 HTTP 插件源下载并校验摘要
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Bootstrap_HttpFeed_VerifiesDigestAndWritesPackage(CancellationToken cancellationToken)
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        using var staging = CreateStagingCopy(static _ => { });
        var feedDirectory = Directory.CreateTempSubdirectory("furion-http-feed-pack-");
        var outputDirectory = Directory.CreateTempSubdirectory("furion-http-feed-output-");
        var packagePath = Path.Combine(feedDirectory.FullName, "contract-provider.fpkg");
        var (packExit, packOutput) = await RunPackAsync(staging.Source, packagePath);
        await Assert.That(packExit).IsEqualTo(CliExitCodes.Success).Because(packOutput);
        var packageBytes = await File.ReadAllBytesAsync(packagePath, cancellationToken);
        var digest = Convert.ToHexString(SHA256.HashData(packageBytes));
        var port = GetFreePort();
        using var listener = new HttpListener();
        listener.Prefixes.Add("http://127.0.0.1:" + port + "/");
        listener.Start();
        var serving = ServeHttpFeedAsync(listener, packageBytes, digest, cancellationToken);
        try
        {
            var (exitCode, output) = await RunCommandCapturingAsync(() => BootstrapCommand.RunAsync([
                "--output", outputDirectory.FullName,
                "--source", "http://127.0.0.1:" + port + "/feed/index.json",
                "--plugin", "contract-provider"
            ]));

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success).Because(output);
            var bundled = Path.Combine(outputDirectory.FullName, "furion-bundled", "contract-provider.fpkg");
            await Assert.That(File.Exists(bundled)).IsTrue();
            await Assert.That((await File.ReadAllBytesAsync(bundled, cancellationToken)).SequenceEqual(packageBytes)).IsTrue();
        }
        finally
        {
            listener.Stop();
            await serving;
            feedDirectory.Delete(recursive: true);
            outputDirectory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 验证 HTTP 插件源摘要不符时拒绝写入目标文件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Bootstrap_HttpFeedDigestMismatch_ReportsPackageInvalid(CancellationToken cancellationToken)
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        using var staging = CreateStagingCopy(static _ => { });
        var feedDirectory = Directory.CreateTempSubdirectory("furion-http-bad-digest-pack-");
        var outputDirectory = Directory.CreateTempSubdirectory("furion-http-bad-digest-output-");
        var packagePath = Path.Combine(feedDirectory.FullName, "contract-provider.fpkg");
        var (packExit, packOutput) = await RunPackAsync(staging.Source, packagePath);
        await Assert.That(packExit).IsEqualTo(CliExitCodes.Success).Because(packOutput);
        var packageBytes = await File.ReadAllBytesAsync(packagePath, cancellationToken);
        var port = GetFreePort();
        using var listener = new HttpListener();
        listener.Prefixes.Add("http://127.0.0.1:" + port + "/");
        listener.Start();
        var serving = ServeHttpFeedAsync(listener, packageBytes, new string('0', 64), cancellationToken);
        try
        {
            var (exitCode, error) = await RunCommandCapturingErrorAsync(() => BootstrapCommand.RunAsync([
                "--output", outputDirectory.FullName,
                "--source", "http://127.0.0.1:" + port + "/feed/index.json",
                "--plugin", "contract-provider"
            ]));

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.IOError);
            var failure = ParseFailure(error.Trim());
            await Assert.That(failure.Code).IsEqualTo(FurionDefaults.PluginFeedPackageInvalidCode);
            await Assert.That(File.Exists(Path.Combine(outputDirectory.FullName, "furion-bundled", "contract-provider.fpkg"))).IsFalse();
        }
        finally
        {
            listener.Stop();
            await serving;
            feedDirectory.Delete(recursive: true);
            outputDirectory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 提供一个只包含单个插件包的测试插件源
    /// </summary>
    /// <param name="listener">监听器</param>
    /// <param name="packageBytes">插件包字节</param>
    /// <param name="digest">搜索元数据声明的摘要</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task ServeHttpFeedAsync(HttpListener listener, byte[] packageBytes, string digest, CancellationToken cancellationToken)
    {
        try
        {
            while (listener.IsListening && !cancellationToken.IsCancellationRequested)
            {
                var context = await listener.GetContextAsync().ConfigureAwait(false);
                var path = context.Request.Url!.AbsolutePath;
                byte[] body;
                string contentType;
                if (path == "/feed/index.json")
                {
                    contentType = "application/json";
                    body = Encoding.UTF8.GetBytes(
                        "{\"version\":1,\"name\":\"Test\",\"resources\":[" +
                        "{\"@type\":\"Furion.PluginFeed.Search/1.0.0\",\"@id\":\"search\"}," +
                        "{\"@type\":\"Furion.PluginFeed.Package/1.0.0\",\"@id\":\"packages/{id}/{version}\"}," +
                        "{\"@type\":\"Furion.PluginFeed.Download/1.0.0\",\"@id\":\"packages/{id}/{version}/download\"}]}");
                }
                else if (path == "/feed/search")
                {
                    contentType = "application/json";
                    body = Encoding.UTF8.GetBytes(
                        "{\"items\":[{\"id\":\"contract-provider\",\"name\":\"Contract Provider\",\"latestVersion\":\"1.0.0\"," +
                        "\"versions\":[{\"version\":\"1.0.0\",\"sha256\":\"" + digest + "\",\"sizeBytes\":" + packageBytes.Length +
                        ",\"yanked\":false}]}],\"total\":1}");
                }
                else if (path == "/feed/packages/contract-provider/1.0.0/download")
                {
                    contentType = "application/vnd.furion.plugin+zip";
                    body = packageBytes;
                }
                else
                {
                    context.Response.StatusCode = 404;
                    context.Response.Close();
                    continue;
                }

                context.Response.ContentType = contentType;
                context.Response.ContentLength64 = body.Length;
                await context.Response.OutputStream.WriteAsync(body, cancellationToken).ConfigureAwait(false);
                context.Response.Close();
            }
        }
        catch (Exception exception) when (exception is HttpListenerException or ObjectDisposedException or OperationCanceledException)
        {
        }
    }

    /// <summary>
    /// 运行命令并同时捕获标准输出与标准错误
    /// </summary>
    /// <param name="run">要运行的命令</param>
    /// <returns>退出码与合并输出</returns>
    private static async Task<(int ExitCode, string Output)> RunCommandCapturingAsync(Func<Task<int>> run)
    {
        var originalOut = Console.Out;
        var originalError = Console.Error;
        using var writer = new StringWriter();
        Console.SetOut(writer);
        Console.SetError(writer);
        try
        {
            var exitCode = await run();
            return (exitCode, writer.ToString());
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
        }
    }

    /// <summary>
    /// 运行命令并只捕获标准错误
    /// </summary>
    /// <param name="run">要运行的命令</param>
    /// <returns>退出码与标准错误文本</returns>
    private static async Task<(int ExitCode, string Error)> RunCommandCapturingErrorAsync(Func<Task<int>> run)
    {
        var originalError = Console.Error;
        using var writer = new StringWriter();
        Console.SetError(writer);
        try
        {
            var exitCode = await run();
            return (exitCode, writer.ToString());
        }
        finally
        {
            Console.SetError(originalError);
        }
    }
}
