// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Furion.Tool.Tests;

/// <summary>
/// 命令行稳定错误码、管理面端点缺失与上传路径的测试
/// </summary>
/// <remarks>
/// 打包失败码必须登记且带修复建议。
/// 管理面 404 映射为端点缺失稳定码。
/// 上传体积以打开后的流长度为准。
/// </remarks>
public sealed partial class ToolCommandTests
{
    /// <summary>
    /// 验证输出目录拒绝访问时报登记过的稳定错误码
    /// </summary>
    /// <remarks>
    /// 该码由打包命令在捕获拒绝访问异常时发出，必须同时出现在错误码注册表里。
    /// </remarks>
    [Test]
    public async Task Pack_AccessDenied_ReportsRegisteredCode()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        using var staging = CreateStagingCopy(static _ => { });
        var outputDirectory = Directory.CreateTempSubdirectory("furion-pack-denied-");
        var outputPath = Path.Combine(outputDirectory.FullName, string.Concat("plugin", ".", "fpkg"));
        BlockPackOutput(outputPath, outputDirectory.FullName);
        try
        {
            var (exitCode, output) = await RunPackAsync(staging.Source, outputPath);

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.IOError);
            var failure = ParseFailure(output);
            await Assert.That(failure.Code).IsEqualTo("plugin.io.access_denied");

            await Assert.That(string.IsNullOrWhiteSpace(failure.Remediation)).IsFalse()
                .Because("a registered failure code must carry an actionable remediation.");
        }
        finally
        {
            UnblockPackOutput(outputPath, outputDirectory.FullName);
            outputDirectory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 验证打包实际抛出的五个失败码都带可执行修复建议
    /// </summary>
    /// <remarks>
    /// 覆盖缺少清单、端点文件缺失、目标框架不兼容、输出拒绝访问与输出不可写五条路径。
    /// </remarks>
    [Test]
    public async Task Pack_FailureCodes_AllCarryRemediation()
    {
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);

        using (var staging = CreateStagingCopy(static _ => { }))
        {
            File.Delete(Path.Combine(staging.Source, "furion-plugin.json"));
            var outputDirectory = Directory.CreateTempSubdirectory("furion-pack-remediation-manifest-");
            try
            {
                var (exitCode, output) = await RunPackAsync(staging.Source, Path.Combine(outputDirectory.FullName, string.Concat("plugin", ".", "fpkg")));
                await AssertPackFailureAsync(exitCode, output, "plugin.package.manifest_not_found", CliExitCodes.PackValidationError);
            }
            finally
            {
                outputDirectory.Delete(recursive: true);
            }
        }

        using (var staging = CreateStagingCopy(manifest =>
        {
            manifest["endpoints"] = new JsonArray
            {
                new JsonObject
                {
                    ["method"] = "GET",
                    ["path"] = "/asset",
                    ["file"] = "missing.txt",
                    ["anonymous"] = true
                }
            };
        }))
        {
            var outputDirectory = Directory.CreateTempSubdirectory("furion-pack-remediation-endpoint-");
            try
            {
                var (exitCode, output) = await RunPackAsync(staging.Source, Path.Combine(outputDirectory.FullName, string.Concat("plugin", ".", "fpkg")));
                await AssertPackFailureAsync(exitCode, output, "plugin.package.endpoint_file_missing", CliExitCodes.PackValidationError);
            }
            finally
            {
                outputDirectory.Delete(recursive: true);
            }
        }

        using (var staging = CreateStagingCopy(static _ => { }))
        {
            Directory.CreateDirectory(Path.Combine(staging.Source, "lib", "net10.0"));
            var outputDirectory = Directory.CreateTempSubdirectory("furion-pack-remediation-framework-");
            try
            {
                var (exitCode, output) = await RunPackAsync(staging.Source, Path.Combine(outputDirectory.FullName, string.Concat("plugin", ".", "fpkg")));
                await AssertPackFailureAsync(exitCode, output, "plugin.target_framework_incompatible", CliExitCodes.PackValidationError);
            }
            finally
            {
                outputDirectory.Delete(recursive: true);
            }
        }

        using (var staging = CreateStagingCopy(static _ => { }))
        {
            var outputDirectory = Directory.CreateTempSubdirectory("furion-pack-remediation-denied-");
            var outputPath = Path.Combine(outputDirectory.FullName, string.Concat("plugin", ".", "fpkg"));
            BlockPackOutput(outputPath, outputDirectory.FullName);
            try
            {
                var (exitCode, output) = await RunPackAsync(staging.Source, outputPath);
                await AssertPackFailureAsync(exitCode, output, "plugin.io.access_denied", CliExitCodes.IOError);
            }
            finally
            {
                UnblockPackOutput(outputPath, outputDirectory.FullName);
                outputDirectory.Delete(recursive: true);
            }
        }

        using (var staging = CreateStagingCopy(static _ => { }))
        {
            var blockingFile = Path.Combine(Path.GetTempPath(), "furion-pack-remediation-blocker-" + Guid.NewGuid().ToString("N"));
            await File.WriteAllTextAsync(blockingFile, "blocker");
            try
            {
                var (exitCode, output) = await RunPackAsync(staging.Source, Path.Combine(blockingFile, "nested", string.Concat("plugin", ".", "fpkg")));
                await AssertPackFailureAsync(exitCode, output, "cli.io.output_unwritable", CliExitCodes.IOError);
            }
            finally
            {
                File.Delete(blockingFile);
            }
        }
    }

    /// <summary>
    /// 验证安装被宿主以 404 拒绝时报告管理面端点缺失
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_NotFound_ReportsEndpointMissing(CancellationToken cancellationToken)
    {
        var packagePath = Path.Combine(Path.GetTempPath(), "furion-cli-endpoint-missing-" + Guid.NewGuid().ToString("N") + ".fpkg");
        await File.WriteAllBytesAsync(packagePath, [0x1, 0x2, 0x3], cancellationToken);
        try
        {
            using var server = FakeServer.Start(404, "not found");
            CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);

            var (exitCode, error) = await RunCapturingErrorAsync(() => PluginCommand.RunInstallAsync([packagePath, "--http", server.BaseUrl]));

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.InternalError);
            var failure = ParseFailure(error);
            await Assert.That(failure.Code).IsEqualTo("cli.management_endpoint_missing");
            await Assert.That(string.IsNullOrWhiteSpace(failure.Remediation)).IsFalse()
                .Because("endpoint missing must tell the caller how to fix the management base URL.");
            await Assert.That(failure.Remediation).Contains("--http");
        }
        finally
        {
            File.Delete(packagePath);
        }
    }

    /// <summary>
    /// 验证重启被宿主以 404 拒绝时报告管理面端点缺失
    /// </summary>
    [Test]
    public async Task Restart_NotFound_ReportsEndpointMissing()
    {
        using var server = FakeServer.Start(404, "not found");
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);

        var (exitCode, error) = await RunCapturingErrorAsync(() => RestartCommand.RunAsync(["--http", server.BaseUrl]));

        await Assert.That(exitCode).IsEqualTo(CliExitCodes.InternalError);
        var failure = ParseFailure(error);
        await Assert.That(failure.Code).IsEqualTo("cli.management_endpoint_missing");
        await Assert.That(string.IsNullOrWhiteSpace(failure.Remediation)).IsFalse()
            .Because("endpoint missing must tell the caller how to fix the management base URL.");
    }

    /// <summary>
    /// 验证把目录当包上传时按用法错误拒绝且不发送请求
    /// </summary>
    [Test]
    public async Task Install_DirectoryPath_ReportsUsage()
    {
        using var server = FakeServer.Start(200, """{"plugins":[]}""");
        CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);
        var packageDirectory = Directory.CreateTempSubdirectory("furion-install-directory-");
        try
        {
            var (exitCode, error) = await RunCapturingErrorAsync(() => PluginCommand.RunInstallAsync([packageDirectory.FullName, "--http", server.BaseUrl]));

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.UsageError);
            var failure = ParseFailure(error);
            await Assert.That(failure.Code).IsEqualTo("cli.package_unreadable");
            await Assert.That(server.RequestCount).IsEqualTo(0)
                .Because("a directory is rejected before any upload request is sent.");
        }
        finally
        {
            packageDirectory.Delete(recursive: true);
        }
    }

    /// <summary>
    /// 验证上传体积取打开后的流长度而不是冻结的旧长度
    /// </summary>
    /// <remarks>
    /// 先在磁盘上取一次长度，再把文件换成更大的内容，模拟检查与打开之间的变化。
    /// 客户端上限同样以打开后的流长度为准。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_PackageChangedAfterStat_DoesNotTrustStaleSize(CancellationToken cancellationToken)
    {
        var packagePath = Path.Combine(Path.GetTempPath(), "furion-cli-stale-size-" + Guid.NewGuid().ToString("N") + ".fpkg");
        var staleLength = 3;
        await File.WriteAllBytesAsync(packagePath, new byte[staleLength], cancellationToken);
        var staleStat = new FileInfo(packagePath).Length;
        var payload = new byte[4097];
        for (var index = 0; index < payload.Length; index++)
        {
            payload[index] = (byte)(index % 251);
        }

        await File.WriteAllBytesAsync(packagePath, payload, cancellationToken);
        try
        {
            using var server = FakeServer.Start(200, """{"plugins":["demo"]}""");
            CliAmbient.Globals = new CliGlobals(true, CliVerbosity.Quiet, false);

            var exitCode = await PluginCommand.RunInstallAsync([packagePath, "--http", server.BaseUrl]);

            await Assert.That(exitCode).IsEqualTo(CliExitCodes.Success);
            await Assert.That(staleStat).IsEqualTo(staleLength);
            await Assert.That(server.LastContentLength).IsEqualTo((long)payload.Length)
                .Because("Content-Length must be the opened stream length, not a stale stat value.");
            await Assert.That(server.LastReceivedBodyLength).IsEqualTo((long)payload.Length)
                .Because("the host must receive exactly the bytes stated by Content-Length.");
            await Assert.That(server.LastContentLength).IsNotEqualTo(staleStat)
                .Because("the stale value observed before the file changed must not drive the upload size.");

            using (var oversized = new FileStream(packagePath, FileMode.Create, FileAccess.Write))
            {
                oversized.SetLength((512L * 1024 * 1024) + 1);
            }

            var (oversizedExitCode, oversizedError) = await RunCapturingErrorAsync(() => PluginCommand.RunInstallAsync([packagePath, "--http", server.BaseUrl]));
            await Assert.That(oversizedExitCode).IsEqualTo(CliExitCodes.UsageError)
                .Because("the client upload ceiling must be checked against the opened stream length.");
            await Assert.That(ParseFailure(oversizedError).Code).IsEqualTo("cli.package_too_large");
            await Assert.That(server.RequestCount).IsEqualTo(1)
                .Because("an oversized package must be rejected before the upload request is sent.");
        }
        finally
        {
            File.Delete(packagePath);
        }
    }

    /// <summary>
    /// 让打包写入确定地以拒绝访问失败
    /// </summary>
    /// <remarks>
    /// Windows 预置只读且带 zip 头的产物挡住覆盖。
    /// Unix 把输出目录置为不可写以挡住临时文件。
    /// </remarks>
    /// <param name="outputPath">产物路径</param>
    /// <param name="outputDirectory">产物目录</param>
    private static void BlockPackOutput(string outputPath, string outputDirectory)
    {
        if (OperatingSystem.IsWindows())
        {
            File.WriteAllBytes(outputPath, [0x50, 0x4B, 0x03, 0x04]);
            File.SetAttributes(outputPath, FileAttributes.ReadOnly);
            return;
        }

        File.SetUnixFileMode(outputDirectory, UnixFileMode.UserRead | UnixFileMode.UserExecute);
    }

    /// <summary>
    /// 解除打包输出的拒绝访问状态
    /// </summary>
    /// <param name="outputPath">产物路径</param>
    /// <param name="outputDirectory">产物目录</param>
    private static void UnblockPackOutput(string outputPath, string outputDirectory)
    {
        if (OperatingSystem.IsWindows())
        {
            if (File.Exists(outputPath))
            {
                File.SetAttributes(outputPath, FileAttributes.Normal);
            }

            return;
        }

        if (Directory.Exists(outputDirectory))
        {
            File.SetUnixFileMode(outputDirectory, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
        }
    }

    /// <summary>
    /// 断言一次打包失败带上了期望的错误码与退出码，且修复建议非空
    /// </summary>
    /// <param name="exitCode">实际退出码</param>
    /// <param name="output">合并的标准输出与标准错误</param>
    /// <param name="expectedCode">期望的错误码</param>
    /// <param name="expectedExitCode">期望的退出码</param>
    /// <returns>断言任务</returns>
    private static async Task AssertPackFailureAsync(int exitCode, string output, string expectedCode, int expectedExitCode)
    {
        await Assert.That(exitCode).IsEqualTo(expectedExitCode)
            .Because($"{expectedCode} must map to exit code {expectedExitCode}.");
        var failure = ParseFailure(output);
        await Assert.That(failure.Code).IsEqualTo(expectedCode);
        await Assert.That(string.IsNullOrWhiteSpace(failure.Remediation)).IsFalse()
            .Because($"{expectedCode} must carry an actionable remediation in error.remediation.");
    }

    /// <summary>
    /// 解析 JSON 失败对象的错误字段
    /// </summary>
    /// <param name="json">错误对象文本</param>
    /// <returns>错误码、消息与修复建议</returns>
    private static (string Code, string Message, string? Remediation) ParseFailure(string json)
    {
        using var document = JsonDocument.Parse(json);
        var error = document.RootElement.GetProperty("error");
        return (error.GetProperty("code").GetString()!, error.GetProperty("message").GetString()!, error.GetProperty("remediation").GetString());
    }

    /// <summary>
    /// 运行命令并捕获标准错误
    /// </summary>
    /// <param name="run">要运行的命令</param>
    /// <returns>退出码与标准错误文本</returns>
    private static async Task<(int ExitCode, string Error)> RunCapturingErrorAsync(Func<Task<int>> run)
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

    /// <summary>
    /// 返回固定状态码的本地管理面
    /// </summary>
    /// <remarks>
    /// 记录请求元数据并完整读取请求体，供上传断言使用。
    /// </remarks>
    private sealed class FakeServer : IDisposable
    {
        /// <summary>
        /// HTTP 监听器
        /// </summary>
        private readonly HttpListener _listener = new();

        /// <summary>
        /// 后台处理任务
        /// </summary>
        private readonly Task _task;

        /// <summary>
        /// 停止信号
        /// </summary>
        private readonly CancellationTokenSource _cts = new();

        /// <summary>
        /// 初始化并启动本地服务
        /// </summary>
        /// <param name="statusCode">响应状态码</param>
        /// <param name="body">响应正文</param>
        private FakeServer(int statusCode, string body)
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            BaseUrl = $"http://127.0.0.1:{port}";
            _listener.Prefixes.Add(BaseUrl + "/");
            _listener.Start();
            _task = Task.Run(() => ServeAsync(statusCode, body));
        }

        /// <summary>
        /// 管理面基地址
        /// </summary>
        public string BaseUrl { get; }

        /// <summary>
        /// 最近一次请求的授权头
        /// </summary>
        public string? LastAuthorization { get; private set; }

        /// <summary>
        /// 最近一次请求的方法
        /// </summary>
        public string? LastMethod { get; private set; }

        /// <summary>
        /// 最近一次请求的路径
        /// </summary>
        public string? LastPath { get; private set; }

        /// <summary>
        /// 最近一次请求的查询串
        /// </summary>
        public string? LastQuery { get; private set; }

        /// <summary>
        /// 已处理请求的路径清单
        /// </summary>
        public List<string> Paths { get; } = [];

        /// <summary>
        /// 最近一次请求声明的正文长度
        /// </summary>
        public long LastContentLength { get; private set; }

        /// <summary>
        /// 最近一次请求实际收到的正文字节数
        /// </summary>
        public long LastReceivedBodyLength { get; private set; }

        /// <summary>
        /// 已处理的请求数
        /// </summary>
        public int RequestCount { get; private set; }

        /// <summary>
        /// 启动服务
        /// </summary>
        /// <param name="statusCode">响应状态码</param>
        /// <param name="body">响应正文</param>
        /// <returns>服务实例</returns>
        public static FakeServer Start(int statusCode, string body) => new(statusCode, body);

        /// <summary>
        /// 处理请求
        /// </summary>
        /// <param name="statusCode">响应状态码</param>
        /// <param name="body">响应正文</param>
        /// <returns>处理任务</returns>
        private async Task ServeAsync(int statusCode, string body)
        {
            while (!_cts.IsCancellationRequested)
            {
                HttpListenerContext context;
                try
                {
                    context = await _listener.GetContextAsync();
                }
                catch (Exception)
                {
                    return;
                }

                LastAuthorization = context.Request.Headers["Authorization"];
                LastMethod = context.Request.HttpMethod;
                LastPath = context.Request.Url?.AbsolutePath;
                LastQuery = context.Request.Url?.Query;
                LastContentLength = context.Request.ContentLength64;
                if (LastPath is { } requestPath)
                {
                    Paths.Add(requestPath);
                }
                try
                {
                    var buffer = new byte[81920];
                    long received = 0;
                    int read;
                    while ((read = await context.Request.InputStream.ReadAsync(buffer, _cts.Token)) > 0)
                    {
                        received += read;
                    }

                    LastReceivedBodyLength = received;
                }
                catch (Exception)
                {
                    return;
                }

                RequestCount++;
                context.Response.StatusCode = statusCode;
                context.Response.ContentType = "application/json";
                var payload = Encoding.UTF8.GetBytes(body);
                context.Response.ContentLength64 = payload.Length;
                await context.Response.OutputStream.WriteAsync(payload, _cts.Token);
                context.Response.Close();
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            _cts.Cancel();
            _listener.Stop();
            _listener.Close();
            _task.Wait(TimeSpan.FromSeconds(5));
        }
    }
}
