// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Furion.Tool.Tests;

/// <summary>
/// 工具命令的真实宿主端到端测试
/// </summary>
/// <remarks>
/// 启动仓库内置样例宿主，命令经真实 HTTP 管理面执行。
/// </remarks>
public sealed partial class FurionToolCliCommandTests
{
    /// <summary>
    /// 验证安装、升级、禁用、启用、卸载在真实宿主上闭环
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Extended)]
    public async Task LiveHost_InstallUpgradeDisableEnableUninstall_RoundTrip(CancellationToken cancellationToken)
    {
        await using var host = await RealToolHost.StartAsync(cancellationToken);
        using var packageV1 = await CreateFrontendPackageAsync(host.DataRoot, "live-roundtrip", "1.0.0", cancellationToken);
        using var packageV2 = await CreateFrontendPackageAsync(host.DataRoot, "live-roundtrip", "2.0.0", cancellationToken);
        CliAmbient.Globals = new CliGlobals(false, CliVerbosity.Quiet, false);

        await Assert.That(await PluginCommand.RunInstallAsync(CliArgs(host, packageV1.Path))).IsEqualTo(CliExitCodes.Success);
        await WaitPluginVersionAsync(host, "live-roundtrip", "1.0.0");

        await Assert.That(await PluginCommand.RunUpgradeAsync(CliArgs(host, packageV2.Path))).IsEqualTo(CliExitCodes.Success);
        await WaitPluginVersionAsync(host, "live-roundtrip", "2.0.0");

        await Assert.That(await PluginCommand.RunDisableAsync(CliArgs(host, "live-roundtrip"))).IsEqualTo(CliExitCodes.Success);
        await WaitPluginStateAsync(host, "live-roundtrip", "Disabled");

        await Assert.That(await PluginCommand.RunEnableAsync(CliArgs(host, "live-roundtrip"))).IsEqualTo(CliExitCodes.Success);
        await WaitPluginStateAsync(host, "live-roundtrip", "Enabled");

        await Assert.That(await PluginCommand.RunUninstallAsync(CliArgs(host, "live-roundtrip"))).IsEqualTo(CliExitCodes.Success);
        await WaitPluginAbsentAsync(host, "live-roundtrip");
    }

    /// <summary>
    /// 验证降级未显式放行时被宿主拒绝且提示 --allow-downgrade
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Extended)]
    public async Task LiveHost_UpgradeDowngradeWithoutFlag_Exits7_AndNamesAllowDowngrade(CancellationToken cancellationToken)
    {
        await using var host = await RealToolHost.StartAsync(cancellationToken);
        using var packageV1 = await CreateFrontendPackageAsync(host.DataRoot, "live-downgrade", "1.0.0", cancellationToken);
        using var packageV2 = await CreateFrontendPackageAsync(host.DataRoot, "live-downgrade", "2.0.0", cancellationToken);
        CliAmbient.Globals = new CliGlobals(false, CliVerbosity.Quiet, false);
        await Assert.That(await PluginCommand.RunInstallAsync(CliArgs(host, packageV2.Path))).IsEqualTo(CliExitCodes.Success);
        await WaitPluginVersionAsync(host, "live-downgrade", "2.0.0");

        var (rejectedExit, rejectedError) = await RunCapturingErrorAsync(
            () => PluginCommand.RunUpgradeAsync(CliArgs(host, packageV1.Path)));
        await Assert.That(rejectedExit).IsEqualTo(CliExitCodes.HostRejected);
        await Assert.That(rejectedError).Contains("--allow-downgrade");

        var allowedArgs = CliArgs(host, packageV1.Path).Concat(["--allow-downgrade"]).ToArray();
        await Assert.That(await PluginCommand.RunUpgradeAsync(allowedArgs)).IsEqualTo(CliExitCodes.Success);
        await WaitPluginVersionAsync(host, "live-downgrade", "1.0.0");
    }

    /// <summary>
    /// 验证安装进程内插件后激活、路由可访问，卸载后路由消失
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Extended)]
    public async Task LiveHost_InstallInProcessPlugin_ActivatesAndUnloads(CancellationToken cancellationToken)
    {
        var repositoryRoot = RealToolHost.FindRepositoryRoot();
        var pluginOutput = Path.Combine(repositoryRoot, "backend", "tests", "Furion.Tests.HotInstallPlugin", "bin",
            RealToolHost.ResolveConfiguration(), "net11.0");
        if (!Directory.Exists(pluginOutput))
        {
            throw new InvalidOperationException("The in-process test plugin was not built at '" + pluginOutput + "'.");
        }

        var staging = Directory.CreateTempSubdirectory("furion-live-inprocess-");
        foreach (var file in Directory.EnumerateFiles(pluginOutput, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(pluginOutput, file);
            var destination = Path.Combine(staging.FullName, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(destination)!);
            File.Copy(file, destination);
        }

        var packagePath = Path.Combine(staging.FullName, "hot-demo.fpkg");
        var packExit = await PackCommand.RunAsync(["--source", staging.FullName, "--output", packagePath]).WaitAsync(cancellationToken);
        if (packExit != CliExitCodes.Success)
        {
            throw new InvalidOperationException("Packing the in-process probe package failed with exit code " + packExit + ".");
        }

        await using var host = await RealToolHost.StartAsync(cancellationToken);
        CliAmbient.Globals = new CliGlobals(false, CliVerbosity.Quiet, false);
        await Assert.That(await PluginCommand.RunInstallAsync(CliArgs(host, packagePath))).IsEqualTo(CliExitCodes.Success);
        await WaitPluginVersionAsync(host, "hot-demo", "1.0.0");

        using var client = new HttpClient { BaseAddress = new Uri(host.BaseUrl), Timeout = TimeSpan.FromSeconds(10) };
        var declared = await client.GetAsync("/furion/hot-demo/declared", cancellationToken);
        await Assert.That((int)declared.StatusCode).IsEqualTo(200);
        await Assert.That(await declared.Content.ReadAsStringAsync(cancellationToken)).Contains("declared-text");

        await Assert.That(await PluginCommand.RunUninstallAsync(CliArgs(host, "hot-demo"))).IsEqualTo(CliExitCodes.Success);
        await WaitPluginAbsentAsync(host, "hot-demo");
        var removed = await client.GetAsync("/furion/hot-demo/declared", cancellationToken);
        await Assert.That((int)removed.StatusCode).IsEqualTo(404);
    }

    /// <summary>
    /// 验证 --remove-data 删除插件数据目录，不带开关时保留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Extended)]
    public async Task LiveHost_UninstallRemoveData_DeletesPluginDataDirectory(CancellationToken cancellationToken)
    {
        await using var host = await RealToolHost.StartAsync(cancellationToken);
        using var package = await CreateFrontendPackageAsync(host.DataRoot, "live-data", "1.0.0", cancellationToken);
        CliAmbient.Globals = new CliGlobals(false, CliVerbosity.Quiet, false);
        await Assert.That(await PluginCommand.RunInstallAsync(CliArgs(host, package.Path))).IsEqualTo(CliExitCodes.Success);
        await WaitPluginVersionAsync(host, "live-data", "1.0.0");

        var dataDirectory = Path.Combine(host.DataDirectory, "live-data");
        Directory.CreateDirectory(dataDirectory);
        await File.WriteAllTextAsync(Path.Combine(dataDirectory, "marker.txt"), "kept until removed");

        await Assert.That(await PluginCommand.RunUninstallAsync(CliArgs(host, "live-data"))).IsEqualTo(CliExitCodes.Success);
        await WaitPluginAbsentAsync(host, "live-data");
        await Assert.That(Directory.Exists(dataDirectory)).IsTrue()
            .Because("uninstall without --remove-data must keep the plugin data directory");

        await Assert.That(await PluginCommand.RunInstallAsync(CliArgs(host, package.Path))).IsEqualTo(CliExitCodes.Success);
        await WaitPluginVersionAsync(host, "live-data", "1.0.0");
        Directory.CreateDirectory(dataDirectory);
        await File.WriteAllTextAsync(Path.Combine(dataDirectory, "marker.txt"), "retained without flag");
        var removeDataArgs = CliArgs(host, "live-data").Concat(["--remove-data"]).ToArray();
        await Assert.That(await PluginCommand.RunUninstallAsync(removeDataArgs)).IsEqualTo(CliExitCodes.Success);
        await WaitPluginAbsentAsync(host, "live-data");
        await WaitDataDirectoryRemovedAsync(dataDirectory);
    }

    /// <summary>
    /// 验证 diagnose 对干净的真实宿主返回成功
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Extended)]
    public async Task LiveHost_DiagnoseClean_ReturnsSuccess(CancellationToken cancellationToken)
    {
        await using var host = await RealToolHost.StartAsync(cancellationToken);
        CliAmbient.Globals = new CliGlobals(false, CliVerbosity.Quiet, false);

        var exitCode = await DiagnoseCommand.RunAsync(["--http-only", "--http", host.ManagementBase, "--token", host.Token]);

        await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success);
    }

    /// <summary>
    /// 打包两次同输入与同签名时间得到字节一致产物
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Extended)]
    public async Task Pack_SignedAtFixed_ProducesByteIdenticalPackage(CancellationToken cancellationToken)
    {
        CliAmbient.Globals = new CliGlobals(false, CliVerbosity.Quiet, false);
        using var staging = CreateStagingCopy(static _ => { });
        var outputDirectory = Directory.CreateTempSubdirectory("furion-repro-");
        var firstPath = Path.Combine(outputDirectory.FullName, "first.fpkg");
        var secondPath = Path.Combine(outputDirectory.FullName, "second.fpkg");
        var keyPath = Path.Combine(outputDirectory.FullName, "author.pem");
        using var rsa = RSA.Create(2048);
        await File.WriteAllTextAsync(keyPath, rsa.ExportPkcs8PrivateKeyPem());
        try
        {
            var firstExit = await PackCommand.RunAsync(["--source", staging.Source, "--output", firstPath,
                "--key-file", keyPath, "--signer", "Repro <r@example.com>", "--signed-at", "2026-01-01T00:00:00Z"]);
            var secondExit = await PackCommand.RunAsync(["--source", staging.Source, "--output", secondPath,
                "--key-file", keyPath, "--signer", "Repro <r@example.com>", "--signed-at", "2026-01-01T00:00:00Z"]);

            await Assert.That(firstExit).IsEqualTo(CliExitCodes.Success);
            await Assert.That(secondExit).IsEqualTo(CliExitCodes.Success);
            var firstHash = SHA256.HashData(await File.ReadAllBytesAsync(firstPath));
            var secondHash = SHA256.HashData(await File.ReadAllBytesAsync(secondPath));
            await Assert.That(Convert.ToHexString(firstHash)).IsEqualTo(Convert.ToHexString(secondHash));
        }
        finally
        {
            outputDirectory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 构造插件命令参数，带管理面地址与令牌
    /// </summary>
    /// <param name="host">真实宿主</param>
    /// <param name="value">包路径或插件标识</param>
    /// <returns>命令行参数</returns>
    private static string[] CliArgs(RealToolHost host, string value) =>
        ["--http", host.ManagementBase, "--token", host.Token, value];

    /// <summary>
    /// 生成前端插件的 fpkg 包并返回临时包路径
    /// </summary>
    /// <param name="root">临时根目录</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">插件版本</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>可释放的包路径</returns>
    private static async Task<TemporaryPackage> CreateFrontendPackageAsync(string root, string pluginId, string version, CancellationToken cancellationToken)
    {
        var directory = Directory.CreateTempSubdirectory("furion-live-pkg-");
        var manifest = "{ \"id\": \"" + pluginId + "\", \"name\": \"" + pluginId + "\", \"version\": \"" + version +
                       "\", \"shape\": \"frontend\", \"frontend\": { \"path\": \"wwwroot\", \"entry\": \"index.html\" } }";
        File.WriteAllText(Path.Combine(directory.FullName, "furion-plugin.json"), manifest);
        Directory.CreateDirectory(Path.Combine(directory.FullName, "wwwroot"));
        File.WriteAllText(Path.Combine(directory.FullName, "wwwroot", "index.html"), "<!DOCTYPE html><title>" + pluginId + "</title>");
        var output = Path.Combine(directory.FullName, pluginId + "-" + version + ".fpkg");
        var exitCode = await PackCommand.RunAsync(["--source", directory.FullName, "--output", output]).WaitAsync(cancellationToken);
        if (exitCode != CliExitCodes.Success)
        {
            throw new InvalidOperationException("Packing the live-host probe package failed with exit code " + exitCode + ".");
        }

        return new TemporaryPackage(output, directory);
    }

    /// <summary>
    /// 等待插件版本出现在管理面
    /// </summary>
    /// <param name="host">真实宿主</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">期望版本</param>
    private static async Task WaitPluginVersionAsync(RealToolHost host, string pluginId, string version)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            var record = await host.FindPluginAsync(pluginId);
            if (record is { } found && found.Version == version)
            {
                return;
            }

            await Task.Delay(200);
        }

        throw new TimeoutException("Plugin '" + pluginId + "' version '" + version + "' did not appear within 60 seconds.");
    }

    /// <summary>
    /// 等待插件状态变为指定值
    /// </summary>
    /// <param name="host">真实宿主</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="state">期望状态</param>
    private static async Task WaitPluginStateAsync(RealToolHost host, string pluginId, string state)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            var record = await host.FindPluginAsync(pluginId);
            if (record is { } found && string.Equals(found.State, state, StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            await Task.Delay(200);
        }

        throw new TimeoutException("Plugin '" + pluginId + "' state '" + state + "' was not reached within 60 seconds.");
    }

    /// <summary>
    /// 等待插件从列表消失
    /// </summary>
    /// <param name="host">真实宿主</param>
    /// <param name="pluginId">插件标识</param>
    private static async Task WaitPluginAbsentAsync(RealToolHost host, string pluginId)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            if (await host.FindPluginAsync(pluginId) is null)
            {
                return;
            }

            await Task.Delay(200);
        }

        throw new TimeoutException("Plugin '" + pluginId + "' was still listed within 60 seconds after uninstall.");
    }

    /// <summary>
    /// 等待插件数据目录删除
    /// </summary>
    /// <param name="directory">数据目录</param>
    private static async Task WaitDataDirectoryRemovedAsync(string directory)
    {
        var deadline = DateTime.UtcNow.AddSeconds(60);
        while (DateTime.UtcNow < deadline)
        {
            if (!Directory.Exists(directory))
            {
                return;
            }

            await Task.Delay(200);
        }

        throw new TimeoutException("Plugin data directory '" + directory + "' was not removed within 60 seconds.");
    }

    /// <summary>
    /// 可释放的临时包
    /// </summary>
    /// <param name="path">包文件路径</param>
    /// <param name="directory">包所在临时目录</param>
    private sealed class TemporaryPackage(string path, DirectoryInfo directory) : IDisposable
    {
        /// <summary>
        /// 包路径
        /// </summary>
        public string Path { get; } = path;

        /// <inheritdoc />
        public void Dispose()
        {
            try
            {
                directory.Delete(recursive: true);
            }
            catch (IOException)
            {
            }
        }
    }

    /// <summary>
    /// 真实样例宿主
    /// </summary>
    private sealed class RealToolHost : IAsyncDisposable
    {
        /// <summary>
        /// 宿主进程
        /// </summary>
        private readonly Process _process;

        /// <summary>
        /// 临时内容根目录
        /// </summary>
        private readonly string _root;

        /// <summary>
        /// 管理面 HTTP 客户端
        /// </summary>
        private readonly HttpClient _client;

        /// <summary>
        /// 管理面访问令牌
        /// </summary>
        private readonly string _token;

        /// <summary>
        /// 初始化真实宿主包装
        /// </summary>
        /// <param name="process">宿主进程</param>
        /// <param name="root">临时内容根目录</param>
        /// <param name="client">管理面 HTTP 客户端</param>
        /// <param name="token">管理面访问令牌</param>
        private RealToolHost(Process process, string root, HttpClient client, string token)
        {
            _process = process;
            _root = root;
            _client = client;
            _token = token;
        }

        /// <summary>
        /// 宿主基址，不含管理面挂载前缀
        /// </summary>
        public string BaseUrl { get; private set; } = string.Empty;

        /// <summary>
        /// 管理面地址，含挂载前缀
        /// </summary>
        public string ManagementBase => BaseUrl + "/furion";

        /// <summary>
        /// 管理面令牌
        /// </summary>
        public string Token => _token;

        /// <summary>
        /// 内容根目录
        /// </summary>
        public string ContentRoot => _root;

        /// <summary>
        /// 插件数据根目录
        /// </summary>
        public string DataDirectory { get; private set; } = string.Empty;

        /// <summary>
        /// 临时文件根目录
        /// </summary>
        public string DataRoot => Path.Combine(_root, "temp");

        /// <summary>
        /// 启动真实样例宿主
        /// </summary>
        /// <remarks>
        /// 没有内置插件包且未配置 <see cref="FurionDefaults.DeveloperPathsVariable" /> 时，
        /// 从仓库内身份与沙箱插件的构建输出装载。
        /// </remarks>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>已就绪的宿主</returns>
        public static async Task<RealToolHost> StartAsync(CancellationToken cancellationToken)
        {
            var repositoryRoot = FindRepositoryRoot();
            var configuration = ResolveConfiguration();
            var hostDirectory = Path.Combine(repositoryRoot, "backend", "samples", "Furion.Samples.Host", "bin",
                configuration, "net11.0");
            var hostDll = Path.Combine(hostDirectory, "Furion.Samples.Host.dll");
            if (!File.Exists(hostDll))
            {
                throw new InvalidOperationException("The sample host was not built at '" + hostDll + "'; build the solution first.");
            }

            var root = Directory.CreateTempSubdirectory("furion-tool-live-").FullName;
            Directory.CreateDirectory(Path.Combine(root, "temp"));
            var dataDirectory = Path.Combine(root, "data");
            var installDirectory = Path.Combine(root, "plugins");
            var port = ReservePort();
            var baseUrl = "http://127.0.0.1:" + port;
            var startInfo = new ProcessStartInfo("dotnet")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                WorkingDirectory = root
            };
            startInfo.ArgumentList.Add(hostDll);
            startInfo.ArgumentList.Add("--contentroot");
            startInfo.ArgumentList.Add(root);
            startInfo.Environment["ASPNETCORE_ENVIRONMENT"] = "Development";
            startInfo.Environment["ASPNETCORE_URLS"] = baseUrl;
            startInfo.Environment["Furion__PluginHost__DataDirectory"] = dataDirectory;
            startInfo.Environment["Furion__PluginHost__InstallDirectory"] = installDirectory;
            var bundledDirectory = Path.Combine(hostDirectory, "furion-bundled");
            startInfo.Environment["Furion__PluginHost__BundledDirectory"] = bundledDirectory;
            if ((!Directory.Exists(bundledDirectory) || Directory.EnumerateFiles(bundledDirectory, "*.fpkg").Any() == false)
                && !startInfo.Environment.ContainsKey(FurionDefaults.DeveloperPathsVariable))
            {
                var pluginRoot = Path.Combine(repositoryRoot, "backend", "plugins");
                var developerPaths = new[]
                {
                    Path.Combine(pluginRoot, "Furion.Identity", "Furion.Identity", "bin", configuration, "net11.0"),
                    Path.Combine(pluginRoot, "Furion.Sandbox", "Furion.Sandbox", "bin", configuration, "net11.0")
                }.Where(Directory.Exists).ToArray();
                if (developerPaths.Length > 0)
                {
                    startInfo.Environment[FurionDefaults.DeveloperPathsVariable] = string.Join(Path.PathSeparator, developerPaths);
                }
            }
            startInfo.Environment["Furion__PluginHost__PackageTrustPolicy"] = "Warn";
            startInfo.Environment["DOTNET_CLI_UI_LANGUAGE"] = "en";
            var process = Process.Start(startInfo)!;
            var stdoutTask = process.StandardOutput.ReadToEndAsync();
            var stderrTask = process.StandardError.ReadToEndAsync();
            try
            {
                var client = new HttpClient { BaseAddress = new Uri(baseUrl), Timeout = TimeSpan.FromSeconds(10) };
                await WaitReadyAsync(client, process, stdoutTask, stderrTask, cancellationToken);
                var credentials = await WaitInitialAdminAsync(dataDirectory, cancellationToken);
                var token = await LoginAsync(client, credentials, cancellationToken);
                token = await ChangeInitialPasswordAsync(client, token, credentials, cancellationToken);
                return new RealToolHost(process, root, client, token)
                {
                    BaseUrl = baseUrl,
                    DataDirectory = dataDirectory
                };
            }
            catch (Exception exception)
            {
                try
                {
                    process.Kill(entireProcessTree: true);
                }
                catch (InvalidOperationException)
                {
                }

                var standardOutput = await ReadTailAsync(stdoutTask);
                var standardError = await ReadTailAsync(stderrTask);
                throw new InvalidOperationException(exception.Message + " stdout: " + standardOutput + " stderr: " + standardError, exception);
            }
        }

        /// <summary>
        /// 按标识查找插件记录
        /// </summary>
        /// <param name="pluginId">插件标识</param>
        /// <returns>插件记录，未找到时为空</returns>
        public async Task<PluginRecord?> FindPluginAsync(string pluginId)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/furion/plugins");
            request.Headers.Authorization = new AuthenticationHeaderValue(FurionDefaults.BearerPrefix.TrimEnd(), _token);
            using var response = await _client.SendAsync(request);
            if (!response.IsSuccessStatusCode)
            {
                return null;
            }

            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var items = document.RootElement.TryGetProperty("items", out var wrapped) ? wrapped : document.RootElement;
            foreach (var item in items.EnumerateArray())
            {
                if (item.TryGetProperty("pluginId", out var id) && id.GetString() == pluginId)
                {
                    return new PluginRecord(
                        id.GetString()!,
                        item.TryGetProperty("version", out var version) ? version.GetString() : null,
                        item.TryGetProperty("state", out var state) ? state.GetString() : null);
                }
            }

            return null;
        }

        /// <inheritdoc />
        public async ValueTask DisposeAsync()
        {
            _client.Dispose();
            try
            {
                if (!_process.HasExited)
                {
                    _process.Kill(entireProcessTree: true);
                    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                    try
                    {
                        await _process.WaitForExitAsync(timeout.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                    }
                }
            }
            catch (InvalidOperationException)
            {
            }

            _process.Dispose();
            for (var attempt = 0; attempt < 20; attempt++)
            {
                try
                {
                    Directory.Delete(_root, recursive: true);
                    break;
                }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
                {
                    if (attempt == 19)
                    {
                        break;
                    }

                    await Task.Delay(100).ConfigureAwait(false);
                }
            }
        }

        /// <summary>
        /// 定位仓库根目录
        /// </summary>
        /// <returns>仓库根目录</returns>
        internal static string FindRepositoryRoot()
        {
            for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            {
                if (File.Exists(Path.Combine(directory.FullName, "backend", "Furion.sln")))
                {
                    return directory.FullName;
                }
            }

            throw new InvalidOperationException("The repository root could not be located from the test output directory.");
        }

        /// <summary>
        /// 解析当前测试程序的构建配置
        /// </summary>
        /// <returns>构建配置名</returns>
        internal static string ResolveConfiguration()
        {
            var targetFramework = new DirectoryInfo(AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar));
            return targetFramework.Parent?.Name ?? "Debug";
        }

        /// <summary>
        /// 选一个空闲回环端口
        /// </summary>
        /// <returns>端口号</returns>
        private static int ReservePort()
        {
            using var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            return ((IPEndPoint)listener.LocalEndpoint).Port;
        }

        /// <summary>
        /// 读取子进程输出尾部
        /// </summary>
        /// <param name="task">读取任务</param>
        /// <returns>最多三万二千字符的首尾输出</returns>
        private static async Task<string> ReadTailAsync(Task<string> task)
        {
            _ = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(2)));
            if (!task.IsCompletedSuccessfully)
            {
                return "<unavailable>";
            }

            var text = task.Result;
            return text.Length <= 64000 ? text : text[..32000] + "\n...<omitted>...\n" + text[^32000..];
        }

        /// <summary>
        /// 等待宿主开始响应
        /// </summary>
        /// <remarks>
        /// 收到非 5xx 响应即视为就绪，未挂管理控制台时的 404 也算就绪。
        /// 5xx 视为未就绪并抛错。
        /// </remarks>
        /// <param name="client">HTTP 客户端</param>
        /// <param name="process">宿主进程</param>
        /// <param name="stdoutTask">标准输出读取任务</param>
        /// <param name="stderrTask">标准错误读取任务</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <exception cref="InvalidOperationException">宿主进程退出或管理面返回 5xx 时抛出</exception>
        /// <exception cref="TimeoutException">120 秒内没有收到响应时抛出</exception>
        /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
        private static async Task WaitReadyAsync(HttpClient client, Process process, Task<string> stdoutTask, Task<string> stderrTask, CancellationToken cancellationToken)
        {
            var deadline = DateTime.UtcNow.AddSeconds(120);
            while (DateTime.UtcNow < deadline)
            {
                if (process.HasExited)
                {
                    var standardOutput = await ReadTailAsync(stdoutTask);
                    var standardError = await ReadTailAsync(stderrTask);
                    throw new InvalidOperationException("The sample host exited before its management surface became ready (exit code " + process.ExitCode + "). stdout: " + standardOutput + " stderr: " + standardError);
                }

                try
                {
                    using var response = await client.GetAsync("/furion/");
                    if ((int)response.StatusCode >= 500)
                    {
                        throw new InvalidOperationException("The sample host management surface returned status " + (int)response.StatusCode + ".");
                    }

                    return;
                }
                catch (HttpRequestException)
                {
                }
                catch (TaskCanceledException)
                {
                }

                await Task.Delay(300, cancellationToken);
            }

            throw new TimeoutException("The sample host management surface did not become ready within 120 seconds.");
        }

        /// <summary>
        /// 等待身份插件写入初始管理员凭据
        /// </summary>
        /// <param name="dataDirectory">插件数据根目录</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>初始管理员凭据</returns>
        private static async Task<(string Username, string Password)> WaitInitialAdminAsync(string dataDirectory, CancellationToken cancellationToken)
        {
            var path = Path.Combine(dataDirectory, "furion-identity", "initial-admin.json");
            var deadline = DateTime.UtcNow.AddSeconds(120);
            while (DateTime.UtcNow < deadline)
            {
                if (File.Exists(path))
                {
                    using var document = JsonDocument.Parse(await File.ReadAllTextAsync(path));
                    var username = document.RootElement.GetProperty("username").GetString();
                    var password = document.RootElement.GetProperty("password").GetString();
                    if (!string.IsNullOrWhiteSpace(username) && !string.IsNullOrWhiteSpace(password))
                    {
                        return (username, password);
                    }
                }

                await Task.Delay(300, cancellationToken);
            }

            throw new TimeoutException("The identity plugin did not provision initial administrator credentials within 120 seconds.");
        }

        /// <summary>
        /// 更换初始管理员口令并重新登录
        /// </summary>
        /// <remarks>
        /// 初始管理员带强制改密标记，改密前权限检查一律拒绝。
        /// </remarks>
        /// <param name="client">HTTP 客户端</param>
        /// <param name="token">首次登录拿到的访问令牌</param>
        /// <param name="credentials">初始管理员凭据</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>改密后重新登录的访问令牌</returns>
        private static async Task<string> ChangeInitialPasswordAsync(HttpClient client, string token, (string Username, string Password) credentials, CancellationToken cancellationToken)
        {
            const string newPassword = "Furion!Tool9-2026";
            using var request = new HttpRequestMessage(HttpMethod.Post, "/furion/furion-identity/profile/password")
            {
                Content = new StringContent(
                    JsonSerializer.Serialize(new { currentPassword = credentials.Password, newPassword }),
                    Encoding.UTF8,
                    "application/json")
            };
            request.Headers.Authorization = new AuthenticationHeaderValue(FurionDefaults.BearerPrefix.TrimEnd(), token);
            using var response = await client.SendAsync(request, cancellationToken);
            response.EnsureSuccessStatusCode();

            return await LoginAsync(client, (credentials.Username, newPassword), cancellationToken);
        }

        /// <summary>
        /// 用给定凭据登录
        /// </summary>
        /// <param name="client">HTTP 客户端</param>
        /// <param name="credentials">登录凭据</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>访问令牌</returns>
        private static async Task<string> LoginAsync(HttpClient client, (string Username, string Password) credentials, CancellationToken cancellationToken)
        {
            var deadline = DateTime.UtcNow.AddSeconds(120);
            while (DateTime.UtcNow < deadline)
            {
                using var content = new StringContent(
                    JsonSerializer.Serialize(new { username = credentials.Username, password = credentials.Password }),
                    Encoding.UTF8,
                    "application/json");
                using var response = await client.PostAsync("/furion/auth/furion-identity/login", content);
                if (response.IsSuccessStatusCode)
                {
                    using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                    var token = document.RootElement.GetProperty("tokens").GetProperty("accessToken").GetString();
                    if (!string.IsNullOrWhiteSpace(token))
                    {
                        return token;
                    }
                }

                await Task.Delay(300, cancellationToken);
            }

            throw new TimeoutException("The initial administrator could not be signed in within 120 seconds.");
        }
    }

    /// <summary>
    /// 管理面插件记录的三个字段
    /// </summary>
    /// <param name="PluginId">插件标识</param>
    /// <param name="Version">插件版本</param>
    /// <param name="State">插件状态</param>
    private sealed record PluginRecord(string PluginId, string? Version, string? State);
}
