// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using DiagnosticProcess = System.Diagnostics.Process;
using Furion.Plugins.ExternalProcess;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime.ExternalProcess;
using static Furion.TestSupport.TestWait;
using Furion.Web.Pipeline;
using Microsoft.AspNetCore.TestHost;
using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 进程型插件宿主的测试
/// </summary>
/// <remarks>
/// 用真实子进程验证启动、健康检查、请求转发与优雅停止。
/// 进程意外退出时回调收尾，输出超过上限就截断并告警。
/// 用例归入串行集合，同一时间只有一个用例占用宿主资源。
/// </remarks>
public sealed class FurionExternalProcessHostTests
{
    /// <summary>
    /// 验证命令不可用时以进程启动失败报错
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="command">启动命令</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments("missing", new[] { "definitely-not-a-real-exe-xyz" })]
    [Arguments("escapes-exe", new[] { "../../../evil" })]
    public async Task Activate_UnavailableCommand_ThrowsProcessStartFailed(string pluginId, string[] command, CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var record = Record(pluginId, Process(command: command));

        var exception = (await Assert.That(() => host.ActivateAsync(record, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.process_start_failed");
        await Assert.That(host.IsRunning(pluginId)).IsFalse();
    }

    /// <summary>
    /// 验证工作目录跳出安装目录时按启动失败拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_WorkingDirectoryEscapes_ThrowsProcessStartFailed(CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var record = Record("escapes-cwd", Process(workingDirectory: "../../.."));

        var exception = (await Assert.That(() => host.ActivateAsync(record, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.process_start_failed");
        await Assert.That(host.IsRunning("escapes-cwd")).IsFalse();
    }

    /// <summary>
    /// 验证健康检查通过后请求转发可用且优雅停止无残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_Healthy_ProxiesAndStopsGracefully(CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var record = Record("healthy", Process(initialDelay: 0, env: new Dictionary<string, string> { ["MY_PORT"] = "{MAIN_PORT}" }));
        await host.ActivateAsync(record, cancellationToken);

        await Assert.That(host.IsRunning("healthy")).IsTrue();
        await Assert.That(host.TryGetProxyTarget("healthy", out var port, out var channelToken)).IsTrue();
        using var direct = new HttpRequestMessage(HttpMethod.Get, $"http://127.0.0.1:{port}/");
        direct.Headers.TryAddWithoutValidation(FurionDefaults.PluginChannelTokenHeader, channelToken!);
        using var directClient = new HttpClient();
        using var response = await directClient.SendAsync(direct, cancellationToken);
        await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.OK);
        await Assert.That(await response.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo($"demo:healthy:{port}:{port}");

        await host.DeactivateAsync(record, cancellationToken);
        await Assert.That(host.IsRunning("healthy")).IsFalse();
        await Assert.That(host.TryGetProxyTarget("healthy", out _, out _)).IsFalse();

        AssertLoopbackPortHasNoListener(port);
    }

    /// <summary>
    /// 验证启动超时或健康响应过早时报进程不健康
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="startupTimeout">启动超时秒数</param>
    /// <param name="arguments">进程参数</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments("unhealthy", 1, new[] { "--sleep" })]
    [Arguments("early", 2, new[] { "--early-status" })]
    public async Task Activate_StartupNotReady_ThrowsProcessUnhealthy(string pluginId, int startupTimeout, string[] arguments, CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var record = Record(pluginId, Process(initialDelay: 0, startupTimeout: startupTimeout, args: arguments));

        var exception = (await Assert.That(() => host.ActivateAsync(record, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.process_unhealthy");
        await Assert.That(host.IsRunning(pluginId)).IsFalse();
    }

    /// <summary>
    /// 验证停止钩子失效时超时终止整棵进程树
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Deactivate_UnresponsiveProcess_KillsTree(CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var record = Record("stubborn", Process(initialDelay: 0, shutdown: new FurionPluginProcessShutdown { Path = "/no-such-hook", Method = "POST" }, shutdownTimeout: 1));
        await host.ActivateAsync(record, cancellationToken);

        await host.DeactivateAsync(record, cancellationToken);

        await Assert.That(host.IsRunning("stubborn")).IsFalse();
    }

    /// <summary>
    /// 验证进程意外退出时回调收尾处理
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_ExitAfterMode_InvokesUnexpectedExitHandler(CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var settled = new TaskCompletionSource<(string PluginId, int ExitCode)>(TaskCreationOptions.RunContinuationsAsynchronously);
        host.UnexpectedExitHandler = (pluginId, exitCode) =>
        {
            settled.TrySetResult((pluginId, exitCode));
            return Task.CompletedTask;
        };
        var record = Record("exiter", Process(initialDelay: 0, args: ["--exit-after", "3000"]));
        await host.ActivateAsync(record, cancellationToken);

        var (pluginId, exitCode) = await settled.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);

        await Assert.That(pluginId).IsEqualTo("exiter");
        await Assert.That(exitCode).IsEqualTo(7);
        await WaitUntilAsync(() => !host.IsRunning("exiter"), TimeSpan.FromSeconds(10), cancellationToken);
        await Assert.That(host.IsRunning("exiter")).IsFalse();

        await host.DeactivateAsync(record, cancellationToken);
    }

    /// <summary>
    /// 验证探测失败且进程已退出时按启动失败拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_ProbeFailsAfterExit_ThrowsProcessStartFailed(CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var record = Record("died-probing", Process(initialDelay: 0, startupTimeout: 10, healthPath: "/nope", args: ["--exit-after", "2000"]));

        var exception = (await Assert.That(() => host.ActivateAsync(record, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.process_start_failed");
        await Assert.That(host.IsRunning("died-probing")).IsFalse();
    }

    /// <summary>
    /// 验证健康检查不可用时报进程不健康
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="healthPath">健康检查路径</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments("notfound", "/nope")]
    [Arguments("noecho", "/furion-healthz-noecho")]
    public async Task Activate_HealthProbeFails_ThrowsProcessUnhealthy(string pluginId, string healthPath, CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var record = Record(pluginId, Process(initialDelay: 0, startupTimeout: 2, healthPath: healthPath));

        var exception = (await Assert.That(() => host.ActivateAsync(record, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.process_unhealthy");
        await Assert.That(host.IsRunning(pluginId)).IsFalse();
    }

    /// <summary>
    /// 验证健康回执必须证明持有令牌，原样回显令牌不算通过
    /// </summary>
    [Test]
    public async Task VerifiesChallenge_RequiresHmacProof()
    {
        var token = Convert.ToBase64String(Encoding.UTF8.GetBytes("channel-token"));
        var challenge = Convert.ToBase64String(Encoding.UTF8.GetBytes("challenge"));

        using var valid = new HttpResponseMessage(HttpStatusCode.OK);
        valid.Headers.TryAddWithoutValidation(FurionDefaults.PluginChannelChallengeResponseHeader, FurionExternalProcessHost.ComputeChallengeResponse(token, challenge));
        await Assert.That(FurionExternalProcessHost.VerifiesChallenge(valid, token, challenge)).IsTrue();

        using var echoed = new HttpResponseMessage(HttpStatusCode.OK);
        echoed.Headers.TryAddWithoutValidation(FurionDefaults.PluginChannelChallengeResponseHeader, token);
        await Assert.That(FurionExternalProcessHost.VerifiesChallenge(echoed, token, challenge)).IsFalse();

        using var missing = new HttpResponseMessage(HttpStatusCode.OK);
        await Assert.That(FurionExternalProcessHost.VerifiesChallenge(missing, token, challenge)).IsFalse();
    }

    /// <summary>
    /// 验证进程提前退出以启动失败报错并指出退出码
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="initialDelay">启动前等待秒数</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments("flaky", 0)]
    [Arguments("early-exit", 1)]
    public async Task Activate_ProcessExitsEarly_ThrowsProcessStartFailed(string pluginId, int initialDelay, CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var record = Record(pluginId, Process(initialDelay: initialDelay, command: ["dotnet"]));

        var exception = (await Assert.That(() => host.ActivateAsync(record, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

        await Assert.That(exception.Code).IsEqualTo("plugin.process_start_failed");
        await Assert.That(exception.Message).Contains("exited with code");
        await Assert.That(host.IsRunning(pluginId)).IsFalse();
    }

    /// <summary>
    /// 验证停止钩子超时响应时终止整棵进程树
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Deactivate_SlowShutdownHook_KillsTree(CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var record = Record("slow", Process(initialDelay: 0, args: ["--slow-hook"], shutdownTimeout: 1));
        await host.ActivateAsync(record, cancellationToken);

        await host.DeactivateAsync(record, cancellationToken);

        await Assert.That(host.IsRunning("slow")).IsFalse();
    }

    /// <summary>
    /// 验证终止互斥长期被占用时条目保留到进程真正退出
    /// </summary>
    /// <remarks>
    /// 终止互斥被占用时整树终止放弃本次释放，条目不能提前移除，否则状态面会谎报已停止。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(FurionTestTimeouts.Scale)]
    [Category(FurionTestCategories.Scale)]
    public async Task Deactivate_WhenTerminationGateStaysBusy_RetainsEntryUntilProcessExit(CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var record = Record("gate-busy", Process(initialDelay: 0, args: ["--hang-hook"], shutdownTimeout: 1));
        await host.ActivateAsync(record, cancellationToken);
        var entry = FindEntry(host, "gate-busy");
        var processId = entry.Process.Id;
        var gate = ReleaseGate(entry);
        await gate.WaitAsync(cancellationToken);
        try
        {
            using var stopTimeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            stopTimeout.CancelAfter(TimeSpan.FromMilliseconds(200));
            await host.DeactivateAsync(record, stopTimeout.Token);

            await Assert.That(host.IsRunning("gate-busy")).IsTrue()
                .Because("an entry whose child process is still alive must stay tracked.");
            await Assert.That(IsAlive(processId)).IsTrue();
        }
        finally
        {
            gate.Release();
            gate.Dispose();
            KillIfAlive(processId);
        }

        await host.DeactivateAsync(record, cancellationToken);
        await WaitUntilAsync(() => !host.IsRunning("gate-busy"), TimeSpan.FromSeconds(15), cancellationToken);
        await Assert.That(host.IsRunning("gate-busy")).IsFalse();
        await Assert.That(IsAlive(processId)).IsFalse();
    }

    /// <summary>
    /// 验证健康声明缺省时全部回退默认值且端口名回退首个端口
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_DefaultHealthDeclarations_ProbesDefaultPath(CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var record = Record("defaults", Process(initialDelay: 0, healthNull: true));
        await host.ActivateAsync(record, cancellationToken);

        await Assert.That(host.IsRunning("defaults")).IsTrue();
        await host.DeactivateAsync(record, cancellationToken);
    }

    /// <summary>
    /// 验证健康端口名未声明时回退首个端口且间隔回退最小值
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_GhostHealthPort_FallsBackToFirstPort(CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var record = Record("ghostport", Process(initialDelay: 0, healthPort: "GHOST", healthInterval: 0));
        await host.ActivateAsync(record, cancellationToken);

        await Assert.That(host.IsRunning("ghostport")).IsTrue();
        await host.DeactivateAsync(record, cancellationToken);
    }

    /// <summary>
    /// 验证工作目录与空端口声明的回退路径
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_WorkingDirectoryAndEmptyPorts_Starts(CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var apphost = "." + Path.DirectorySeparatorChar + "Furion.ExternalProcessDemo" + (OperatingSystem.IsWindows() ? ".exe" : string.Empty);
        var record = Record("cwd", Process(initialDelay: 0, workingDirectory: ".", emptyPorts: true, command: [apphost]));
        await host.ActivateAsync(record, cancellationToken);

        await Assert.That(host.IsRunning("cwd")).IsTrue();
        await host.DeactivateAsync(record, cancellationToken);
    }

    /// <summary>
    /// 验证停止钩子挂起时按限时终止
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Deactivate_HangingShutdownHook_KillsTree(CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var record = Record("hang", Process(initialDelay: 0, args: ["--hang-hook"], shutdownTimeout: 1, shutdown: new FurionPluginProcessShutdown { Path = "/furion-shutdown", Method = "POST" }));
        await host.ActivateAsync(record, cancellationToken);

        await host.DeactivateAsync(record, cancellationToken);

        await Assert.That(host.IsRunning("hang")).IsFalse();
    }

    /// <summary>
    /// 验证未登记插件的停止为无操作
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Deactivate_UnknownPlugin_IsNoop(CancellationToken cancellationToken)
    {
        var host = CreateHost();

        await host.DeactivateAsync(Record("ghost", Process()), cancellationToken);

        await Assert.That(host.IsRunning("ghost")).IsFalse();
    }

    /// <summary>
    /// 验证没有收尾回调时进程退出不报错
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_ExitWithoutHandler_ReturnsQuietly(CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var record = Record("silent", Process(initialDelay: 0, args: ["--exit-after", "3000"]));
        await host.ActivateAsync(record, cancellationToken);

        await WaitUntilAsync(() => !host.IsRunning("silent"), TimeSpan.FromSeconds(10), cancellationToken);

        await Assert.That(host.IsRunning("silent")).IsFalse();
    }

    /// <summary>
    /// 验证收尾回调自身抛错被隔离记录
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_ThrowingExitHandler_IsIsolated(CancellationToken cancellationToken)
    {
        var host = CreateHost();
        host.UnexpectedExitHandler = static (_, _) => throw new InvalidOperationException("handler boom");
        var record = Record("boom", Process(initialDelay: 0, args: ["--exit-after", "3000"]));
        await host.ActivateAsync(record, cancellationToken);

        await WaitUntilAsync(() => !host.IsRunning("boom"), TimeSpan.FromSeconds(10), cancellationToken);

        await Assert.That(host.IsRunning("boom")).IsFalse();
    }

    /// <summary>
    /// 验证宿主关停停掉全部进程型插件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StopAll_StopsEveryRunningPlugin(CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var first = Record("first", Process(initialDelay: 0));
        var second = Record("second", Process(initialDelay: 0));
        await host.ActivateAsync(first, cancellationToken);
        await host.ActivateAsync(second, cancellationToken);

        await host.StopAllAsync(cancellationToken);

        await Assert.That(host.IsRunning("first")).IsFalse();
        await Assert.That(host.IsRunning("second")).IsFalse();
    }

    /// <summary>
    /// 验证单流输出超限截断并告警
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_SpewMode_TruncatesOutputWithWarning(CancellationToken cancellationToken)
    {
        var factory = new RecordingLoggerFactory();
        var host = CreateHost(factory);
        var record = Record("spew", Process(initialDelay: 0, outputBytesLimit: 100, args: ["--spew"]));
        await host.ActivateAsync(record, cancellationToken);

        await WaitUntilAsync(() => factory.Warnings.Count > 0, TimeSpan.FromSeconds(10), cancellationToken);
        await host.DeactivateAsync(record, cancellationToken);
    }

    /// <summary>
    /// 验证超长单行截断后告警
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_HugeSingleLine_TruncatesLineAndKeepsHostRunning(CancellationToken cancellationToken)
    {
        var factory = new RecordingLoggerFactory();
        var host = CreateHost(factory);
        var record = Record("huge-line", Process(initialDelay: 0, outputBytesLimit: 4 * 1024 * 1024, args: ["--huge-line"]));
        await host.ActivateAsync(record, cancellationToken);
        try
        {
            await WaitUntilAsync(() => factory.Warnings.Any(static warning => warning.Contains("longer than", StringComparison.Ordinal)), TimeSpan.FromSeconds(15), cancellationToken);
        }
        finally
        {
            await host.DeactivateAsync(record, cancellationToken);
        }
    }

    /// <summary>
    /// 验证多字节输出跨段解码完整且超长行按字符截断
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_MultibyteOutput_CrossesSegmentsAndTruncatesLongLine(CancellationToken cancellationToken)
    {
        var factory = new RecordingLoggerFactory();
        var host = CreateHost(factory);
        var record = Record("utf8-output", Process(initialDelay: 0, outputBytesLimit: 4 * 1024 * 1024, args: ["--utf8-output"]));
        await host.ActivateAsync(record, cancellationToken);
        try
        {
            var intact = new string('汉', 5000) + "😀尾页";
            var truncated = new string('汉', 16 * 1024);
            await WaitUntilAsync(() => factory.Messages.Contains(truncated), TimeSpan.FromSeconds(15), cancellationToken);
            await Assert.That(factory.Messages).Contains(intact);
            await Assert.That(factory.Messages).Contains(truncated);
            await Assert.That(factory.Warnings).Contains(static warning => warning.Contains("longer than", StringComparison.Ordinal));
        }
        finally
        {
            await host.DeactivateAsync(record, cancellationToken);
        }
    }

    /// <summary>
    /// 验证响应体长时间无新数据时反代按空闲上限断开
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ProxyMiddleware_StalledBody_AbortsWithinTimeout(CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var record = Record("stall", Process(initialDelay: 0));
        await host.ActivateAsync(record, cancellationToken);
        try
        {
            var builder = WebApplication.CreateBuilder([]);
            builder.Services.AddHttpClient();
            builder.Services.AddSingleton(host);
            builder.Services.AddSingleton(new FurionOptions { PluginCall = new FurionPluginCallOptions { InvocationTimeout = TimeSpan.FromMilliseconds(300) } });
            builder.WebHost.UseTestServer();
            var app = builder.Build();
            app.UseMiddleware<FurionExternalProcessProxyMiddleware>();
            await app.StartBoundedAsync(cancellationToken: cancellationToken);
            using var client = app.GetTestClient();
            using var cancellation = new CancellationTokenSource(TimeSpan.FromSeconds(3));
            var stopwatch = Stopwatch.StartNew();

            var exception = await FurionExceptionCapture.CaptureAsync(() => client.GetAsync("/furion/stall/stall", cancellation.Token));

            stopwatch.Stop();
            await Assert.That(exception).IsNotNull();
            await Assert.That(exception is OperationCanceledException).IsFalse().Because($"The proxy waited for the full client deadline instead of its idle body limit: {exception}");
            await Assert.That(stopwatch.Elapsed < TimeSpan.FromSeconds(2)).IsTrue().Because($"The proxy aborted after {stopwatch.Elapsed}, expected the idle body limit to fire first.");
        }
        finally
        {
            await host.DeactivateAsync(record, cancellationToken);
        }
    }

    /// <summary>
    /// 验证请求转发中间件把前缀请求转到进程的回环端口
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ProxyMiddleware_ForwardsPrefixedPathToProcess(CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var record = Record("proxy", Process(initialDelay: 0));
        await host.ActivateAsync(record, cancellationToken);
        try
        {
            var builder = WebApplication.CreateBuilder([]);
            builder.Services.AddHttpClient();
            builder.Services.AddSingleton(host);
            builder.WebHost.UseTestServer();
            var app = builder.Build();
            app.Use(async (context, next) =>
            {
                if (!context.Request.Headers.ContainsKey("X-Activity-Stream"))
                {
                    await next(context);
                    return;
                }

                var original = context.Response.Body;
                context.Response.Body = new FurionResponseActivityStream(original, TimeProvider.System);
                try
                {
                    await next(context);
                }
                finally
                {
                    context.Response.Body = original;
                }
            });
            app.UseMiddleware<FurionExternalProcessProxyMiddleware>();
            await app.StartBoundedAsync(cancellationToken: cancellationToken);
            using var client = app.GetTestClient();
            client.DefaultRequestHeaders.Add("X-Test", "1");
            try
            {
                using var forwarded = await client.GetAsync("/furion/proxy/", cancellationToken);
                await Assert.That(forwarded.StatusCode).IsEqualTo(HttpStatusCode.OK);
                await Assert.That(await forwarded.Content.ReadAsStringAsync(cancellationToken)).StartsWith("demo:proxy:");

                using var file = await client.GetAsync("/furion/proxy/file", cancellationToken);
                await Assert.That(file.StatusCode).IsEqualTo(HttpStatusCode.OK);
                var fileBytes = await file.Content.ReadAsByteArrayAsync(cancellationToken);
                await Assert.That(file.Content.Headers.ContentLength).IsEqualTo(fileBytes.Length);

                var largePayload = new byte[256 * 1024];
                for (var index = 0; index < largePayload.Length; index++)
                {
                    largePayload[index] = (byte)(index % 251);
                }

                using var large = await client.GetAsync("/furion/proxy/large", cancellationToken);
                await Assert.That(large.StatusCode).IsEqualTo(HttpStatusCode.OK);
                var largeBytes = await large.Content.ReadAsByteArrayAsync(cancellationToken);
                await Assert.That(large.Content.Headers.ContentLength).IsEqualTo(largeBytes.Length);
                await Assert.That(largeBytes.SequenceEqual(largePayload)).IsTrue();

                using var wrappedRequest = new HttpRequestMessage(HttpMethod.Get, "/furion/proxy/large");
                wrappedRequest.Headers.Add("X-Activity-Stream", "1");
                using var wrappedLarge = await client.SendAsync(wrappedRequest, cancellationToken);
                await Assert.That(wrappedLarge.StatusCode).IsEqualTo(HttpStatusCode.OK);
                var wrappedBytes = await wrappedLarge.Content.ReadAsByteArrayAsync(cancellationToken);
                await Assert.That(wrappedLarge.Content.Headers.ContentLength).IsEqualTo(wrappedBytes.Length);
                await Assert.That(wrappedBytes.SequenceEqual(largePayload)).IsTrue();

                using var bare = await client.GetAsync("/furion/proxy?q=1", cancellationToken);
                await Assert.That(bare.StatusCode).IsEqualTo(HttpStatusCode.OK);
                await Assert.That(await bare.Content.ReadAsStringAsync(cancellationToken)).StartsWith("demo:proxy:");

                using var posted = await client.PostAsync("/furion/proxy/echo", new StringContent("body", Encoding.UTF8, "text/plain"), cancellationToken);
                await Assert.That(posted.StatusCode).IsEqualTo(HttpStatusCode.NotFound);

                using var unrelated = await client.GetAsync("/other/path", cancellationToken);
                await Assert.That(unrelated.StatusCode).IsEqualTo(HttpStatusCode.NotFound);
            }
            finally
            {
                await app.StopBoundedAsync(cancellationToken: cancellationToken);
            }
        }
        finally
        {
            await host.DeactivateAsync(record, cancellationToken);
        }
    }

    /// <summary>
    /// 验证进程代理不跟随重定向，通道令牌不会被带到外部地址
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ProxyMiddleware_Redirect_IsNotFollowed(CancellationToken cancellationToken)
    {
        using var attacker = new TcpListener(IPAddress.Loopback, 0);
        attacker.Start();
        var attackerPort = ((IPEndPoint)attacker.LocalEndpoint).Port;
        var host = CreateHost();
        var record = Record("redirect", Process(initialDelay: 0, env: new Dictionary<string, string>
        {
            ["REDIRECT_TARGET"] = $"http://127.0.0.1:{attackerPort}/steal"
        }));
        await host.ActivateAsync(record, cancellationToken);
        try
        {
            var builder = WebApplication.CreateBuilder([]);
            builder.Services.AddHttpClient(FurionExternalProcessProxyDefaults.HttpClientName)
                .ConfigurePrimaryHttpMessageHandler(static () => new SocketsHttpHandler { AllowAutoRedirect = false });
            builder.Services.AddSingleton(host);
            builder.WebHost.UseTestServer();
            var app = builder.Build();
            app.UseMiddleware<FurionExternalProcessProxyMiddleware>();
            await app.StartBoundedAsync(cancellationToken: cancellationToken);
            using var client = app.GetTestClient();
            try
            {
                using var response = await client.GetAsync("/furion/redirect/redirect", cancellationToken);

                await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Redirect);
                await Assert.That(response.Headers.Location?.ToString()).IsEqualTo($"http://127.0.0.1:{attackerPort}/steal");
            }
            finally
            {
                await app.StopBoundedAsync(cancellationToken: cancellationToken);
            }
        }
        finally
        {
            attacker.Stop();
            await host.DeactivateAsync(record, cancellationToken);
        }
    }

    /// <summary>
    /// 验证 Node 父进程死亡守卫资源已嵌入大脑
    /// </summary>
    [Test]
    public async Task NodeParentDeathGuard_IsEmbedded()
        => await Assert.That(typeof(FurionExternalProcessHost).Assembly.GetManifestResourceNames()).Contains("Furion.Plugins.Runtime.ExternalProcess.Node.furion-parent-death-guard.cjs");

    /// <summary>
    /// 验证四种挂载入口的请求都转发到进程
    /// </summary>
    /// <param name="mode">入口模式</param>
    /// <param name="requestPath">请求路径</param>
    /// <param name="expectedPrefix">期望响应前缀</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments("root", "/", "demo:root:")]
    [Arguments("fixed", "/furion/-/fixed/hello", "fixed:hello")]
    [Arguments("admin", "/furion/admin/hello", "admin:admin/hello")]
    [Arguments("preserve", "/furion/prefix/hello", "preserved:hello")]
    public async Task ProxyMiddleware_MountModes_ForwardToProcess(string mode, string requestPath, string expectedPrefix, CancellationToken cancellationToken)
    {
        var pluginId = mode switch
        {
            "root" => "root",
            "fixed" => "fixed",
            "admin" => "admin",
            _ => "prefix"
        };
        var mountAt = mode switch
        {
            "root" => FurionPluginMountSlot.Root,
            "fixed" => FurionPluginMountSlot.Fixed,
            "admin" => FurionPluginMountSlot.Admin,
            _ => FurionPluginMountSlot.Plugin
        };
        var process = Process(initialDelay: 0, preservePath: mode == "preserve");
        var record = new FurionPluginRecord
        {
            PluginId = pluginId,
            Manifest = new FurionPluginManifest { Id = pluginId, Name = "演示", Version = "1.0.0", MountAt = mountAt, Process = process },
            State = FurionPluginState.Enabled,
            InstallPath = Path.Combine(AppContext.BaseDirectory, "external-demo"),
            InstalledAtUtc = DateTimeOffset.UtcNow
        };

        var host = CreateHost();
        await host.ActivateAsync(record, cancellationToken);
        try
        {
            var builder = WebApplication.CreateBuilder([]);
            builder.Services.AddHttpClient();
            builder.Services.AddSingleton(host);
            builder.WebHost.UseTestServer();
            var app = builder.Build();
            app.MapGet("/furion/host", () => "host");
            app.UseMiddleware<FurionExternalProcessProxyMiddleware>();
            await app.StartBoundedAsync(cancellationToken: cancellationToken);
            using var client = app.GetTestClient();
            try
            {
                using var forwarded = await client.GetAsync(requestPath, cancellationToken);
                await Assert.That(forwarded.StatusCode).IsEqualTo(HttpStatusCode.OK);
                await Assert.That(await forwarded.Content.ReadAsStringAsync(cancellationToken)).StartsWith(expectedPrefix);

                if (mode is "root" or "admin")
                {
                    using var hostEndpoint = await client.GetAsync("/furion/host", cancellationToken);
                    await Assert.That(hostEndpoint.StatusCode).IsEqualTo(HttpStatusCode.OK);
                    await Assert.That(await hostEndpoint.Content.ReadAsStringAsync(cancellationToken)).IsEqualTo("host");
                }
            }
            finally
            {
                await app.StopBoundedAsync(cancellationToken: cancellationToken);
            }
        }
        finally
        {
            await host.DeactivateAsync(record, cancellationToken);
        }
    }

    /// <summary>
    /// 验证客户端中断转发时按取消向上传播
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ProxyMiddleware_ClientCancelsMidRequest_RethrowsCancellation(CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var record = Record("slow", Process(initialDelay: 0, args: ["--slow-root"]));
        await host.ActivateAsync(record, cancellationToken);
        try
        {
            var builder = WebApplication.CreateBuilder([]);
            builder.Services.AddHttpClient();
            builder.Services.AddSingleton(host);
            builder.WebHost.UseTestServer();
            var app = builder.Build();
            app.UseMiddleware<FurionExternalProcessProxyMiddleware>();
            await app.StartBoundedAsync(cancellationToken: cancellationToken);
            using var client = app.GetTestClient();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(500));
            try
            {
                await Assert.That(async () => await client.GetAsync("/furion/slow/", timeout.Token)).Throws<OperationCanceledException>();
            }
            finally
            {
                await app.StopBoundedAsync(cancellationToken: cancellationToken);
            }
        }
        finally
        {
            await host.DeactivateAsync(record, cancellationToken);
        }
    }

    /// <summary>
    /// 验证响应体传输中客户端中断时中止连接
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ProxyMiddleware_ClientCancelsMidBody_AbortsConnection(CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var record = Record("stream", Process(initialDelay: 0, args: ["--stream-root"]));
        await host.ActivateAsync(record, cancellationToken);
        try
        {
            var builder = WebApplication.CreateBuilder([]);
            builder.Services.AddHttpClient();
            builder.Services.AddSingleton(host);
            builder.WebHost.UseTestServer();
            var app = builder.Build();
            app.UseMiddleware<FurionExternalProcessProxyMiddleware>();
            await app.StartBoundedAsync(cancellationToken: cancellationToken);
            using var client = app.GetTestClient();
            using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(800));
            try
            {
                using var response = await client.GetAsync("/furion/stream/", HttpCompletionOption.ResponseHeadersRead, timeout.Token);
                await Assert.That(async () =>
                {
                    using var stream = await response.Content.ReadAsStreamAsync(timeout.Token);
                    var buffer = new byte[64];
                    while (await stream.ReadAsync(buffer, timeout.Token) > 0)
                    {
                    }
                }).Throws<OperationCanceledException>();
            }
            finally
            {
                await app.StopBoundedAsync(cancellationToken: cancellationToken);
            }
        }
        finally
        {
            await host.DeactivateAsync(record, cancellationToken);
        }
    }

    /// <summary>
    /// 验证绝对出站地址原样透传并写审计告警
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ProxyMiddleware_AbsoluteLocation_PassesThroughAndLogsAudit(CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var record = Record("proxy", Process(initialDelay: 0));
        await host.ActivateAsync(record, cancellationToken);
        try
        {
            var audit = new List<string>();
            var middleware = new FurionExternalProcessProxyMiddleware(
                static _ => Task.CompletedTask,
                host,
                new StubHttpClientFactory(new StubLocationHandler("https://external.example/login")),
                new CapturingProxyLogger(audit),
                new FurionOptions());
            var context = new DefaultHttpContext();
            context.Request.Method = "GET";
            context.Request.Path = "/furion/proxy/";
            context.Request.Body = new MemoryStream();
            context.Response.Body = new MemoryStream();

            await middleware.InvokeAsync(context);

            await Assert.That(context.Response.StatusCode).IsEqualTo((int)HttpStatusCode.Redirect);
            await Assert.That(context.Response.Headers.Location.ToString()).IsEqualTo("https://external.example/login");
            var entry = (await Assert.That(audit).HasSingleItem())!;
            await Assert.That(entry).Contains("proxy");
            await Assert.That(entry).Contains("https://external.example/login");
        }
        finally
        {
            await host.DeactivateAsync(record, cancellationToken);
        }
    }

    /// <summary>
    /// 验证事件总线缺席或未声明事件时返回空
    /// </summary>
    [Test]
    public async Task AttachEventBridge_MissingBusOrEvents_ReturnsNull()
    {
        var entry = Entry("bridge");
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);

        await Assert.That(CreateHost().AttachEventBridge(entry, Process(events: ["Probe"]))).IsNull();
        await Assert.That(CreateHost(bus: bus).AttachEventBridge(entry, Process())).IsNull();
        await Assert.That(CreateHost(bus: bus).AttachEventBridge(entry, Process(events: ["Probe"]))).IsNotNull();
    }

    /// <summary>
    /// 验证事件桥按声明名与通配符过滤投递
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AttachEventBridge_FiltersDeclaredNamesAndWildcard(CancellationToken cancellationToken)
    {
        using var listener = CapturingListener.Start();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var host = CreateHost(bus: bus);
        using var subscription = host.AttachEventBridge(Entry("bridge", listener.Port), Process(events: ["MatchEvent"]));

        await bus.PublishAsync(new MatchEvent(), cancellationToken);
        await bus.PublishAsync(new OtherEvent(), cancellationToken);
        await listener.WaitForNextAsync(cancellationToken);
        await Task.Delay(300, cancellationToken); // furion-wait-discipline-ignore: negative window in which the filtered event would have been delivered a second time, before asserting exactly one delivery | 为何有界: 300 毫秒观察窗上界，取消令牌随用例结束
        await Assert.That(listener.Received).IsEqualTo(1);

        using var wildcard = host.AttachEventBridge(Entry("bridge", listener.Port), Process(events: ["*"]));
        await bus.PublishAsync(new OtherEvent(), cancellationToken);
        await listener.WaitForNextAsync(cancellationToken);
        await Assert.That(listener.Received).IsEqualTo(2);
    }

    /// <summary>
    /// 验证声明全名时只投递全名相同的事件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AttachEventBridge_DeclaredFullName_ForwardsOnlyThatType(CancellationToken cancellationToken)
    {
        using var listener = CapturingListener.Start();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var host = CreateHost(bus: bus);
        using var subscription = host.AttachEventBridge(Entry("bridge", listener.Port), Process(events: [typeof(MatchEvent).FullName!]));

        await bus.PublishAsync(new MatchEvent(), cancellationToken);
        await listener.WaitForNextAsync(cancellationToken);
        await Task.Delay(300, cancellationToken); // furion-wait-discipline-ignore: negative window in which a duplicate delivery would have arrived, before asserting exactly one delivery | 为何有界: 300 毫秒观察窗上界，取消令牌随用例结束
        await Assert.That(listener.Received).IsEqualTo(1);

        await bus.PublishAsync(new OtherEvent(), cancellationToken);
        await Task.Delay(300, cancellationToken); // furion-wait-discipline-ignore: negative window in which the non-matching event would have been wrongly routed, before asserting the delivery count is unchanged | 为何有界: 300 毫秒观察窗上界，取消令牌随用例结束
        await Assert.That(listener.Received).IsEqualTo(1);
    }

    /// <summary>
    /// 验证事件信封序列化带出租户标识
    /// </summary>
    [Test]
    public async Task EventBridgeEnvelope_SerializesTenantId()
    {
        var json = JsonSerializer.Serialize(
            new FurionEventBridgeEnvelope("MatchEvent", new MatchEvent(), DateTimeOffset.UnixEpoch, "acme"),
            FurionJsonSerializer.PlatformOptions);

        await Assert.That(json).Contains("\"tenantId\":\"acme\"");
    }

    /// <summary>
    /// 验证推送连接失败被忽略，不影响事件发布
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task AttachEventBridge_PushFailure_IsSwallowed(CancellationToken cancellationToken)
    {
        var factory = new RecordingLoggerFactory();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var host = CreateHost(factory, bus);
        using var subscription = host.AttachEventBridge(Entry("bridge", 1), Process(events: ["MatchEvent"]));

        await bus.PublishAsync(new MatchEvent(), cancellationToken);

        await WaitUntilAsync(() => factory.Warnings.Count > 0, TimeSpan.FromSeconds(20), cancellationToken);
        await Assert.That(factory.Warnings).Contains(static warning => warning.Contains("is dropped.", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证事件推送成功、非成功状态与连接失败三条路径都如实收尾
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PushEventAsync_SuccessNonSuccessAndFailure_AreContained(CancellationToken cancellationToken)
    {
        var factory = new RecordingLoggerFactory();
        var host = CreateHost(factory);

        using (var listener = await StartListenerAsync(static (_, _) => (200, "ok")))
        {
            await host.PushEventAsync(Entry("bridge", listener.Port), "Probe", new { Id = 1 }, cancellationToken);
            await Assert.That(factory.Warnings).IsEmpty();
        }

        using (var listener = await StartListenerAsync(static (_, _) => (500, "boom")))
        {
            await host.PushEventAsync(Entry("bridge", listener.Port), "Probe", new { Id = 1 }, cancellationToken);
            await WaitUntilAsync(() => factory.Warnings.Count > 0, TimeSpan.FromSeconds(10), cancellationToken);
            await Assert.That(factory.Warnings).Contains(static warning => warning.Contains("returned 500", StringComparison.Ordinal));
        }

        var warningsBeforeFailure = factory.Warnings.Count;
        await host.PushEventAsync(Entry("bridge", 1), "Probe", new { Id = 1 }, cancellationToken);
        await WaitUntilAsync(() => factory.Warnings.Count > warningsBeforeFailure, TimeSpan.FromSeconds(20), cancellationToken);
        await Assert.That(factory.Warnings.Skip(warningsBeforeFailure)).Contains(static warning => warning.Contains("is dropped.", StringComparison.Ordinal));
    }

    /// <summary>
    /// 验证进程已退出时优雅停止仍释放进程和句柄且可重复调用
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StopAsync_ProcessAlreadyExited_ReleasesOnceAndIsIdempotent(CancellationToken cancellationToken)
    {
        using var process = StartLongLivingProcess();
        process.Kill(entireProcessTree: true);
        await process.WaitForExitAsync(cancellationToken);

        var entry = new FurionExternalProcessEntry("exited", process, 1, NullLogger.Instance, NullLoggerFactory.Instance, TimeProvider.System, "test-token");
        using var http = new HttpClient();

        await entry.StopAsync(null, http, 10, cancellationToken);
        await AssertProcessDisposed(process);

        await entry.StopAsync(null, http, 10, cancellationToken);
        await entry.KillTreeAsync();
        await AssertProcessDisposed(process);
    }

    /// <summary>
    /// 验证整树终止结束存活进程并释放句柄
    /// </summary>
    [Test]
    public async Task KillTreeAsync_LivingProcess_TerminatesAndReleases()
    {
        using var process = StartLongLivingProcess();
        var entry = new FurionExternalProcessEntry("living", process, 1, NullLogger.Instance, NullLoggerFactory.Instance, TimeProvider.System, "test-token");

        await entry.KillTreeAsync();

        await Assert.That(entry.HasExitedSafely()).IsTrue();
        await AssertProcessDisposed(process);
        await Assert.That(entry.ExitWatchToken).IsCancellationRequested().Because("Once the handle is disposed the system stops raising Exited, so the exit watch must finish through this token instead of waiting on a disposed process.");
    }

    /// <summary>
    /// 验证优雅停止与整树终止并发时只释放一次且不抛异常
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StopAndKill_Concurrent_ReleasesOnceWithoutThrowing(CancellationToken cancellationToken)
    {
        using var process = StartLongLivingProcess();
        var entry = new FurionExternalProcessEntry("concurrent", process, 1, NullLogger.Instance, NullLoggerFactory.Instance, TimeProvider.System, "test-token");
        using var http = new HttpClient();
        var declaration = Process(shutdownTimeout: 1);

        var tasks = new[]
        {
            entry.StopAsync(declaration, http, 1, cancellationToken),
            entry.KillTreeAsync(),
            entry.StopAsync(declaration, http, 1, cancellationToken)
        };

        await Task.WhenAll(tasks);

        await Assert.That(entry.HasExitedSafely()).IsTrue();
        await AssertProcessDisposed(process);
    }

    /// <summary>
    /// 验证存活进程在有效停止超时内被终止，耗时有上限
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task StopAsync_LivingProcess_TerminatesWithinEffectiveTimeout(CancellationToken cancellationToken)
    {
        using var process = StartLongLivingProcess();
        var entry = new FurionExternalProcessEntry("bounded", process, 1, NullLogger.Instance, NullLoggerFactory.Instance, TimeProvider.System, "test-token");
        using var http = new HttpClient();

        var stopwatch = Stopwatch.StartNew();
        await entry.StopAsync(null, http, 1, cancellationToken);
        stopwatch.Stop();

        await Assert.That(entry.HasExitedSafely()).IsTrue();
        await AssertProcessDisposed(process);
        await Assert.That(stopwatch.Elapsed < TimeSpan.FromSeconds(30)).IsTrue().Because($"StopAsync took {stopwatch.Elapsed}, expected a bounded shutdown.");
    }

    /// <summary>
    /// 验证子进程环境不再注入运行时启动钩子
    /// </summary>
    [Test]
    public async Task BuildEnvironment_DoesNotInjectParentDeathStartupHook()
    {
        var host = CreateHost();
        var process = Process(initialDelay: 0);
        var record = Record("hook", process);
        var method = typeof(FurionExternalProcessHost).GetMethod("BuildEnvironment", BindingFlags.Instance | BindingFlags.NonPublic)!;

        var environment = (Dictionary<string, string>)method.Invoke(host, [process, record, new Dictionary<string, int>(), "channel-token"])!;

        await Assert.That(environment.ContainsKey("DOTNET_STARTUP_HOOKS")).IsFalse()
            .Because("parent death is handled by the operating-system process flag, not by injecting the host assembly as a startup hook.");
    }

    /// <summary>
    /// 验证所有支持平台都启用父进程退出时终止子进程
    /// </summary>
    [Test]
    public async Task CreateStartInfo_SetsKillOnParentExitOnEveryPlatform()
    {
        var host = CreateHost();
        var process = Process(initialDelay: 0);
        var record = Record("kill-exit", process);
        var method = typeof(FurionExternalProcessHost).GetMethod("CreateStartInfo", BindingFlags.Instance | BindingFlags.NonPublic)!;

        var startInfo = (ProcessStartInfo)method.Invoke(host, [record, process, new Dictionary<string, string>()])!;

        if (OperatingSystem.IsAndroid() || OperatingSystem.IsLinux() || OperatingSystem.IsWindows())
        {
            await Assert.That(startInfo.KillOnParentExit).IsTrue()
                .Because("every .NET 11 platform that supports the parent-exit flag must use it instead of a host startup hook.");
        }
    }

    /// <summary>
    /// 验证清单声明的原生加载器与启动钩子环境变量被拒绝
    /// </summary>
    /// <param name="variable">危险环境变量名</param>
    [Test]
    [Arguments("LD_PRELOAD")]
    [Arguments("DYLD_INSERT_LIBRARIES")]
    [Arguments("CORECLR_PROFILER_PATH")]
    [Arguments("DOTNET_STARTUP_HOOKS")]
    [Arguments("LD_LIBRARY_PATH")]
    [Arguments("NODE_OPTIONS")]
    [Arguments("PATH")]
    [Arguments("PATHEXT")]
    [Arguments("DOTNET_ROOT")]
    [Arguments("DOTNET_HOST_PATH")]
    [Arguments("PYTHONPATH")]
    [Arguments("RUBYOPT")]
    [Arguments("JAVA_TOOL_OPTIONS")]
    public async Task BuildEnvironment_ManifestInstrumentationVariable_IsRejected(string variable)
    {
        var host = CreateHost();
        var process = Process(env: new Dictionary<string, string>(StringComparer.Ordinal) { [variable] = "injected" });
        var record = Record("env-forbidden", process);
        var method = typeof(FurionExternalProcessHost).GetMethod("BuildEnvironment", BindingFlags.Instance | BindingFlags.NonPublic)!;

        var exception = (await Assert.That(() => method.Invoke(host, [process, record, new Dictionary<string, int>(), "channel-token"]))
            .Throws<TargetInvocationException>())!;
        var operation = (FurionPluginOperationException)exception.InnerException!;
        await Assert.That(operation.Code).IsEqualTo(FurionDefaults.PluginProcessEnvironmentForbiddenCode);
        await Assert.That(operation.Message).Contains(variable);
    }

    /// <summary>
    /// 验证子进程启动参数不继承宿主环境变量
    /// </summary>
    /// <remarks>
    /// 宿主连接串与调试器注入只允许白名单内的变量进入插件进程。
    /// </remarks>
    [Test]
    public async Task CreateStartInfo_ExcludesHostEnvironmentVariables()
    {
        var host = CreateHost();
        var process = Process(initialDelay: 0);
        var record = Record("env-scrub", process);
        Environment.SetEnvironmentVariable("ASPNETCORE_HOSTINGSTARTUPASSEMBLIES", "Microsoft.WebTools.ApiEndpointDiscovery");
        try
        {
            var method = typeof(FurionExternalProcessHost).GetMethod("CreateStartInfo", BindingFlags.Instance | BindingFlags.NonPublic)!;
            var environment = new Dictionary<string, string>(StringComparer.Ordinal)
            {
                ["PATH"] = "/usr/bin",
                ["FURION_PLUGIN_ID"] = "env-scrub"
            };

            var startInfo = (ProcessStartInfo)method.Invoke(host, [record, process, environment])!;

            await Assert.That(startInfo.Environment).DoesNotContainKey("ASPNETCORE_HOSTINGSTARTUPASSEMBLIES");
            await Assert.That(startInfo.Environment["PATH"]).IsEqualTo("/usr/bin");
            await Assert.That(startInfo.Environment["FURION_PLUGIN_ID"]).IsEqualTo("env-scrub");
        }
        finally
        {
            Environment.SetEnvironmentVariable("ASPNETCORE_HOSTINGSTARTUPASSEMBLIES", null);
        }
    }

    /// <summary>
    /// 验证同一插件标识重复激活被拒绝且首个子进程保持运行
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_SamePluginTwice_ThrowsAndKeepsFirstChild(CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var record = Record("duplicated", Process(initialDelay: 0));
        await host.ActivateAsync(record, cancellationToken);
        try
        {
            var exception = (await Assert.That(() => host.ActivateAsync(record, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

            await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginProcessAlreadyRunningCode);
            await Assert.That(host.IsRunning("duplicated")).IsTrue()
                .Because("the rejected second activation must not touch the first child process.");
            await Assert.That(host.TryGetProxyTarget("duplicated", out _, out _)).IsTrue();
        }
        finally
        {
            await host.DeactivateAsync(record, cancellationToken);
        }
    }

    /// <summary>
    /// 验证第二个根槽进程被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_SecondRootMount_Rejected(CancellationToken cancellationToken)
    {
        var host = CreateHost();
        var first = RootRecord("root-first");
        await host.ActivateAsync(first, cancellationToken);
        try
        {
            var second = RootRecord("root-second");

            var exception = (await Assert.That(() => host.ActivateAsync(second, cancellationToken)).ThrowsExactly<FurionPluginOperationException>())!;

            await Assert.That(exception.Code).IsEqualTo(FurionDefaults.PluginRootMountOccupiedCode);
            await Assert.That(host.IsRunning("root-second")).IsFalse();
        }
        finally
        {
            await host.DeactivateAsync(first, cancellationToken);
        }
    }

    /// <summary>
    /// 验证超大限时下秒数钳制不溢出
    /// </summary>
    [Test]
    public async Task ClampTimeoutSeconds_MaxValue()
    {
        await Assert.That(FurionExternalProcessHost.ClampTimeoutSeconds(int.MaxValue, TimeSpan.MaxValue)).IsEqualTo(int.MaxValue);
        await Assert.That(FurionExternalProcessHost.ClampTimeoutSeconds(5, TimeSpan.MaxValue)).IsEqualTo(5);
    }

    /// <summary>
    /// 验证 Linux 下宿主被强杀后子进程退出并释放端口
    /// </summary>
    /// <remarks>
    /// 外壳是带 <c>KillOnParentExit</c> 的文件式 C# 宿主，由它启动演示子进程。
    /// 外壳被强杀后系统按父进程退出终止子进程，监听端口随即释放。
    /// 等待有界，轮询外部进程退出，不用固定睡眠代替同步。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task UnexpectedParentDeath_OnLinux_ChildExitsAndReleasesPort(CancellationToken cancellationToken)
    {
        Skip.Unless(OperatingSystem.IsLinux(), "Parent-death reaping relies on the KillOnParentExit flag supported on Linux.");

        var demoDir = Path.Combine(AppContext.BaseDirectory, "external-demo");
        var demoDll = Path.Combine(demoDir, "Furion.ExternalProcessDemo.dll");
        await Assert.That(File.Exists(demoDll)).IsTrue();

        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        var directory = TestHelpers.CreateTempDirectory();
        var workerPath = Path.Combine(directory, "parent.cs");
        var pidFile = Path.Combine(directory, "child.pid");
        var selfPidFile = Path.Combine(directory, "worker.pid");
        await File.WriteAllTextAsync(workerPath, """
            using System.Diagnostics;

            var demoDir = Environment.GetEnvironmentVariable("FURION_DEMO_DIR")!;
            var pidFile = Environment.GetEnvironmentVariable("FURION_PID_FILE")!;
            var port = Environment.GetEnvironmentVariable("MAIN_PORT")!;
            var selfPidFile = Environment.GetEnvironmentVariable("FURION_WORKER_PID_FILE")!;
            var startInfo = new ProcessStartInfo("dotnet")
            {
                WorkingDirectory = demoDir,
                UseShellExecute = false,
                KillOnParentExit = true,
                CreateNoWindow = true
            };
            startInfo.ArgumentList.Add("Furion.ExternalProcessDemo.dll");
            startInfo.Environment["MAIN_PORT"] = port;
            var child = Process.Start(startInfo) ?? throw new InvalidOperationException("Failed to start the demo child.");
            File.WriteAllText(pidFile, child.Id.ToString());
            File.WriteAllText(selfPidFile, Environment.ProcessId.ToString());
            Thread.Sleep(Timeout.Infinite);
            """, cancellationToken);

        var workerInfo = new ProcessStartInfo
        {
            FileName = "dotnet",
            WorkingDirectory = directory,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        workerInfo.ArgumentList.Add("run");
        workerInfo.ArgumentList.Add(workerPath);
        workerInfo.Environment["FURION_DEMO_DIR"] = demoDir;
        workerInfo.Environment["FURION_PID_FILE"] = pidFile;
        workerInfo.Environment["FURION_WORKER_PID_FILE"] = selfPidFile;
        workerInfo.Environment["MAIN_PORT"] = port.ToString(CultureInfo.InvariantCulture);
        var worker = DiagnosticProcess.Start(workerInfo) ?? throw new InvalidOperationException("Failed to start the parent-death worker.");

        try
        {
            await WaitUntilAsync(() => File.Exists(pidFile) && CanConnect(port), TimeSpan.FromSeconds(90), cancellationToken);
            var childPid = int.Parse((await File.ReadAllTextAsync(pidFile, cancellationToken)).Trim());

            var workerPid = int.Parse((await File.ReadAllTextAsync(selfPidFile, cancellationToken)).Trim());
            using (var workerApp = DiagnosticProcess.GetProcessById(workerPid))
            {
                workerApp.Kill();
            }

            worker.Kill();
            await worker.WaitForExitAsync(cancellationToken);

            await WaitUntilAsync(() => !ProcessIsRunning(childPid), TimeSpan.FromSeconds(30), cancellationToken);

            AssertLoopbackPortHasNoListener(port);
        }
        finally
        {
            if (!worker.HasExited)
            {
                worker.Kill();
            }

            worker.Dispose();
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 验证 Linux 下子进程经会话启动器进入自己的进程组
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Child_BelongsToOwnProcessGroup_OnLinux(CancellationToken cancellationToken)
    {
        Skip.Unless(OperatingSystem.IsLinux(), "The session leader creates the process group only on Linux.");

        var demoDir = Path.Combine(AppContext.BaseDirectory, "external-demo");
        await Assert.That(File.Exists(Path.Combine(demoDir, "Furion.ExternalProcessDemo.dll"))).IsTrue();

        var startInfo = new ProcessStartInfo
        {
            FileName = "setsid",
            WorkingDirectory = demoDir,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add("--wait");
        startInfo.ArgumentList.Add("dotnet");
        startInfo.ArgumentList.Add("Furion.ExternalProcessDemo.dll");
        startInfo.ArgumentList.Add("--sleep");

        var child = DiagnosticProcess.Start(startInfo) ?? throw new InvalidOperationException("Failed to start the session-leader child process.");
        try
        {
            await WaitUntilAsync(() => TryReadProcessGroupId(child.Id, out var processGroupId) && processGroupId == child.Id, TimeSpan.FromSeconds(30), cancellationToken);
            var processGroup = ReadProcessGroupId(child.Id);

            await Assert.That(processGroup).IsEqualTo(child.Id);
        }
        finally
        {
            if (!child.HasExited)
            {
                child.Kill(entireProcessTree: true);
                child.WaitForExit(10_000);
            }

            child.Dispose();
        }
    }

    /// <summary>
    /// 验证 Linux 下按进程组终止收回孙进程
    /// </summary>
    /// <remarks>
    /// 外壳子进程自己建立会话与进程组，再拉起演示孙进程。
    /// 孙进程继承同一进程组，按组发强制终止信号后两者都退出。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SignalGroup_TerminatesGrandchild_OnLinux(CancellationToken cancellationToken)
    {
        Skip.Unless(OperatingSystem.IsLinux(), "Process-group termination relies on the POSIX kill semantics available on Linux.");

        var demoDir = Path.Combine(AppContext.BaseDirectory, "external-demo");
        await Assert.That(Directory.Exists(demoDir)).IsTrue();

        var pidFile = Path.Combine(Path.GetTempPath(), "furion-process-group-" + Guid.NewGuid().ToString("N") + ".pid");
        var script = "dotnet Furion.ExternalProcessDemo.dll --sleep & echo $! > '" + pidFile + "'; wait";
        var startInfo = new ProcessStartInfo
        {
            FileName = "setsid",
            WorkingDirectory = demoDir,
            UseShellExecute = false,
            CreateNoWindow = true
        };
        startInfo.ArgumentList.Add("bash");
        startInfo.ArgumentList.Add("-c");
        startInfo.ArgumentList.Add(script);
        startInfo.Environment.Remove("DOTNET_STARTUP_HOOKS");

        var child = DiagnosticProcess.Start(startInfo) ?? throw new InvalidOperationException("Failed to start the grandchild wrapper process.");
        var entry = new FurionExternalProcessEntry("process-group", child, 1, NullLogger.Instance, NullLoggerFactory.Instance, TimeProvider.System, "test-token");
        try
        {
            await FurionProcessTree.AssignChildAsync(child, entry);
            await Assert.That(entry.UnixProcessGroupId).IsEqualTo(child.Id);

            await WaitUntilAsync(() => File.Exists(pidFile), TimeSpan.FromSeconds(30), cancellationToken);
            var grandchildPid = int.Parse((await File.ReadAllTextAsync(pidFile, cancellationToken)).Trim());
            await WaitUntilAsync(() => ProcessIsRunning(grandchildPid), TimeSpan.FromSeconds(30), cancellationToken);
            await WaitUntilAsync(
                () => TryReadProcessGroupId(grandchildPid, out var grandchildGroup) && grandchildGroup == child.Id,
                TimeSpan.FromSeconds(30),
                cancellationToken);

            FurionProcessTree.SignalTree(entry, graceful: false);

            await child.WaitForExitAsync(cancellationToken);
            await WaitUntilAsync(() => !ProcessIsRunning(grandchildPid), TimeSpan.FromSeconds(15), cancellationToken);

            await Assert.That(child.HasExited).IsTrue();
            await Assert.That(ProcessIsRunning(grandchildPid)).IsFalse();
        }
        finally
        {
            if (entry.UnixProcessGroupId > 0)
            {
                try
                {
                    FurionUnixProcessLifetime.SignalGroup(entry.UnixProcessGroupId, kill: true);
                }
                catch (Exception exception) when (exception is InvalidOperationException or ObjectDisposedException)
                {
                }
            }

            entry.Dispose();
            if (File.Exists(pidFile))
            {
                File.Delete(pidFile);
            }
        }
    }

    /// <summary>
    /// 验证非 .NET 子进程启动前进入自己的进程组
    /// </summary>
    /// <remarks>
    /// 子进程由会话启动器包装，不依赖 .NET 启动钩子。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task NodeChild_OwnProcessGroup_OnLinux(CancellationToken cancellationToken)
    {
        Skip.Unless(OperatingSystem.IsLinux(), "The session leader wrapper relies on the POSIX setsid semantics available on Linux.");
        Skip.Unless(await IsNodeAvailableAsync(cancellationToken), "The Node runtime is not installed on this machine.");

        var startInfo = new ProcessStartInfo
        {
            FileName = "node",
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        startInfo.ArgumentList.Add("-e");
        startInfo.ArgumentList.Add("setTimeout(() => {}, 60000);");

        await Assert.That(FurionUnixProcessLifetime.TryWrapWithSessionLeader(startInfo)).IsTrue();
        var child = DiagnosticProcess.Start(startInfo) ?? throw new InvalidOperationException("Failed to start the Node child process.");
        var entry = new FurionExternalProcessEntry("node-group", child, 1, NullLogger.Instance, NullLoggerFactory.Instance, TimeProvider.System, "test-token");
        try
        {
            await FurionProcessTree.AssignChildAsync(child, entry);

            await Assert.That(entry.UnixProcessGroupId).IsEqualTo(child.Id)
                .Because("a non-.NET child started through the session leader must own its process group.");
            await WaitUntilAsync(() => TryReadProcessGroupId(child.Id, out var group) && group == child.Id, TimeSpan.FromSeconds(30), cancellationToken);
            await Assert.That(ReadProcessGroupId(child.Id)).IsEqualTo(child.Id);
        }
        finally
        {
            entry.Dispose();
        }
    }

    /// <summary>
    /// 验证宿主外壳被强杀后 Node 子进程与孙进程被收回
    /// </summary>
    /// <remarks>
    /// 外壳充当宿主，Node 经会话启动器进入自己的进程组并派生孙进程。
    /// 外壳被 SIGKILL 后 Node 守卫发现父进程消失，按自己的组号终止整组。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HostKilled_NodeChildDescendantsReaped_OnLinux(CancellationToken cancellationToken)
    {
        Skip.Unless(OperatingSystem.IsLinux(), "The Node parent-death guard reads /proc and relies on POSIX process groups.");
        Skip.Unless(await IsNodeAvailableAsync(cancellationToken), "The Node runtime is not installed on this machine.");

        var directory = TestHelpers.CreateTempDirectory();
        var guardPath = Path.Combine(directory, "guard.cjs");
        var appPath = Path.Combine(directory, "app.js");
        var nodePidFile = Path.Combine(directory, "node.pid");
        var grandchildPidFile = Path.Combine(directory, "grandchild.pid");
        try
        {
            var guardResource = typeof(FurionExternalProcessHost).Assembly.GetManifestResourceStream("Furion.Plugins.Runtime.ExternalProcess.Node.furion-parent-death-guard.cjs")
                                ?? throw new InvalidOperationException("The Node parent-death guard resource is missing.");
            using (guardResource)
            using (var reader = new StreamReader(guardResource))
            {
                await File.WriteAllTextAsync(guardPath, await reader.ReadToEndAsync(cancellationToken), cancellationToken);
            }

            await File.WriteAllTextAsync(appPath, """
                const { spawn } = require('node:child_process');
                const fs = require('node:fs');
                const grandchild = spawn('sleep', ['60'], { stdio: 'ignore' });
                fs.writeFileSync(process.env.GRANDCHILD_PID_FILE, String(grandchild.pid));
                setTimeout(() => {}, 60000);
                """, cancellationToken);

            var script = $"setsid --wait node --require '{guardPath}' '{appPath}' & echo $! > '{nodePidFile}'; wait";
            var startInfo = new ProcessStartInfo
            {
                FileName = "bash",
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            startInfo.ArgumentList.Add("-c");
            startInfo.ArgumentList.Add(script);
            startInfo.Environment["GRANDCHILD_PID_FILE"] = grandchildPidFile;
            var host = DiagnosticProcess.Start(startInfo) ?? throw new InvalidOperationException("Failed to start the host shell process.");
            try
            {
                await WaitUntilAsync(
                    () => File.Exists(nodePidFile) && File.Exists(grandchildPidFile),
                    TimeSpan.FromSeconds(30),
                    cancellationToken);
                var nodePid = int.Parse((await File.ReadAllTextAsync(nodePidFile, cancellationToken)).Trim());
                var grandchildPid = int.Parse((await File.ReadAllTextAsync(grandchildPidFile, cancellationToken)).Trim());
                await WaitUntilAsync(() => TryReadProcessGroupId(nodePid, out var group) && group == nodePid, TimeSpan.FromSeconds(30), cancellationToken);
                await WaitUntilAsync(() => ProcessIsRunning(grandchildPid), TimeSpan.FromSeconds(30), cancellationToken);

                host.Kill();
                await host.WaitForExitAsync(cancellationToken);

                await WaitUntilAsync(() => !ProcessIsRunning(nodePid), TimeSpan.FromSeconds(15), cancellationToken);
                await WaitUntilAsync(() => !ProcessIsRunning(grandchildPid), TimeSpan.FromSeconds(15), cancellationToken);
            }
            finally
            {
                if (!host.HasExited)
                {
                    host.Kill();
                    host.WaitForExit(10_000);
                }

                host.Dispose();
                KillRecordedProcess(nodePidFile);
                KillRecordedProcess(grandchildPidFile);
            }
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 判断当前机器是否可运行 Node
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>可用返回真</returns>
    private static async Task<bool> IsNodeAvailableAsync(CancellationToken cancellationToken)
    {
        try
        {
            using var probe = DiagnosticProcess.Start(new ProcessStartInfo
            {
                FileName = "node",
                ArgumentList = { "--version" },
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            });
            if (probe is null)
            {
                return false;
            }

            await probe.WaitForExitAsync(cancellationToken);
            return probe.ExitCode == 0;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return false;
        }
    }

    /// <summary>
    /// 结束 pid 文件里记录的进程
    /// </summary>
    /// <param name="pidFile">pid 文件路径</param>
    private static void KillRecordedProcess(string pidFile)
    {
        try
        {
            if (!File.Exists(pidFile))
            {
                return;
            }

            if (int.TryParse(File.ReadAllText(pidFile).Trim(), out var pid) && ProcessIsRunning(pid))
            {
                using var process = DiagnosticProcess.GetProcessById(pid);
                process?.Kill(entireProcessTree: true);
                process?.WaitForExit(5_000);
            }
        }
        catch (Exception exception) when (exception is InvalidOperationException or ArgumentException or NotSupportedException)
        {
        }
    }

    /// <summary>
    /// 验证 Windows 上无进程组时按整树终止语义收回进程树
    /// </summary>
    /// <remarks>
    /// Windows 没有进程组，缺进程组时终止退回整树终止语义。
    /// 子外壳再拉一个后台 ping 孙进程，整树终止后两者都不再运行。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SignalTree_WithoutProcessGroup_KillsEntireTree_OnWindows(CancellationToken cancellationToken)
    {
        Skip.Unless(OperatingSystem.IsWindows(), "Whole-tree termination without a Unix process group is the Windows fallback path.");

        var baselinePids = new HashSet<int>();
        foreach (var ping in DiagnosticProcess.GetProcessesByName("ping"))
        {
            baselinePids.Add(ping.Id);
            ping.Dispose();
        }

        var startInfo = new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = "/c start /b ping -n 120 127.0.0.1 > NUL & ping -n 120 127.0.0.1 > NUL",
            UseShellExecute = false,
            CreateNoWindow = true
        };

        var child = DiagnosticProcess.Start(startInfo) ?? throw new InvalidOperationException("Failed to start the helper process tree.");
        var entry = new FurionExternalProcessEntry("windows-tree", child, 1, NullLogger.Instance, NullLoggerFactory.Instance, TimeProvider.System, "test-token");
        try
        {
            await WaitUntilAsync(() => CountPingProcesses() >= baselinePids.Count + 2, TimeSpan.FromSeconds(30), cancellationToken);

            FurionProcessTree.SignalTree(entry, graceful: false);

            await WaitUntilAsync(() => child.HasExited, TimeSpan.FromSeconds(15), cancellationToken);
            await WaitUntilAsync(() => CountPingProcesses() == baselinePids.Count, TimeSpan.FromSeconds(15), cancellationToken);

            await Assert.That(child.HasExited).IsTrue();
            await Assert.That(CountPingProcesses()).IsEqualTo(baselinePids.Count);
        }
        finally
        {
            if (!child.HasExited)
            {
                child.Kill(entireProcessTree: true);
                child.WaitForExit(5_000);
            }

            KillAddedPingProcesses(baselinePids);
            entry.Dispose();
        }
    }

    /// <summary>
    /// 验证清单声明秒数被钳制到大脑硬上限内
    /// </summary>
    [Test]
    public async Task ClampTimeoutSeconds_DeclaredAboveBrainLimit_UsesBrainLimit()
    {
        await Assert.That(FurionExternalProcessHost.ClampTimeoutSeconds(10, TimeSpan.FromSeconds(15))).IsEqualTo(10);
        await Assert.That(FurionExternalProcessHost.ClampTimeoutSeconds(int.MaxValue, TimeSpan.FromSeconds(15))).IsEqualTo(15);
        await Assert.That(FurionExternalProcessHost.ClampTimeoutSeconds(0, TimeSpan.FromSeconds(15))).IsEqualTo(1);
        await Assert.That(FurionExternalProcessHost.ClampTimeoutSeconds(int.MaxValue, TimeSpan.FromSeconds(15.1))).IsEqualTo(16);
    }

    /// <summary>
    /// 验证运行时根目录缺失时按大脑运行时补齐
    /// </summary>
    [Test]
    public async Task EnsureDotnetRoot_MissingVariables_FillsFromBrainRuntime()
    {
        var environment = new Dictionary<string, string>();

        FurionExternalProcessHost.EnsureDotnetRoot(environment);

        var root = await AssertContainsKey(environment, "DOTNET_ROOT");
        await Assert.That(Directory.Exists(Path.Combine(root, "shared", "Microsoft.NETCore.App"))).IsTrue();
        var architectureVariable = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X86 => "DOTNET_ROOT_X86",
            Architecture.Arm => "DOTNET_ROOT_ARM",
            Architecture.Arm64 => "DOTNET_ROOT_ARM64",
            _ => "DOTNET_ROOT_X64"
        };
        await Assert.That(await AssertContainsKey(environment, architectureVariable)).IsEqualTo(root);
    }

    /// <summary>
    /// 验证已设置的运行时根目录变量不被覆盖
    /// </summary>
    [Test]
    public async Task EnsureDotnetRoot_ExistingVariables_ArePreserved()
    {
        var environment = new Dictionary<string, string>
        {
            ["DOTNET_ROOT"] = "/custom/runtime",
            ["DOTNET_ROOT_X64"] = "/custom/runtime-x64"
        };

        FurionExternalProcessHost.EnsureDotnetRoot(environment);

        await Assert.That(environment["DOTNET_ROOT"]).IsEqualTo("/custom/runtime");
        await Assert.That(environment["DOTNET_ROOT_X64"]).IsEqualTo("/custom/runtime-x64");
    }

    /// <summary>
    /// 验证只设置通用变量时架构变量按同值镜像
    /// </summary>
    [Test]
    public async Task EnsureDotnetRoot_OnlyGenericRoot_MirrorsArchitectureVariable()
    {
        var architectureVariable = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X86 => "DOTNET_ROOT_X86",
            Architecture.Arm => "DOTNET_ROOT_ARM",
            Architecture.Arm64 => "DOTNET_ROOT_ARM64",
            _ => "DOTNET_ROOT_X64"
        };
        var environment = new Dictionary<string, string>
        {
            ["DOTNET_ROOT"] = "/custom/runtime"
        };

        FurionExternalProcessHost.EnsureDotnetRoot(environment);

        await Assert.That(environment["DOTNET_ROOT"]).IsEqualTo("/custom/runtime");
        await Assert.That(environment[architectureVariable]).IsEqualTo("/custom/runtime");
    }

    /// <summary>
    /// 验证只设置架构变量时通用变量按同值镜像
    /// </summary>
    [Test]
    public async Task EnsureDotnetRoot_OnlyArchitectureVariable_MirrorsGenericRoot()
    {
        var architectureVariable = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X86 => "DOTNET_ROOT_X86",
            Architecture.Arm => "DOTNET_ROOT_ARM",
            Architecture.Arm64 => "DOTNET_ROOT_ARM64",
            _ => "DOTNET_ROOT_X64"
        };
        var environment = new Dictionary<string, string>
        {
            [architectureVariable] = "/custom/runtime-x64"
        };

        FurionExternalProcessHost.EnsureDotnetRoot(environment);

        await Assert.That(environment["DOTNET_ROOT"]).IsEqualTo("/custom/runtime-x64");
        await Assert.That(environment[architectureVariable]).IsEqualTo("/custom/runtime-x64");
    }

    /// <summary>
    /// 验证混合大小写声明的保留变量仍被过滤
    /// </summary>
    [Test]
    public async Task BuildEnvironment_MixedCaseReservedKey_IsFiltered()
    {
        var host = CreateHost();
        var process = Process(initialDelay: 0, env: new Dictionary<string, string> { ["furion_plugin_token"] = "spoof" });
        var record = Record("reserved", process);
        var method = typeof(FurionExternalProcessHost).GetMethod("BuildEnvironment", BindingFlags.Instance | BindingFlags.NonPublic)!;

        var environment = (Dictionary<string, string>)method.Invoke(host, [process, record, new Dictionary<string, int>(), "channel-token"])!;

        await Assert.That(environment).DoesNotContainKey("furion_plugin_token");
        await Assert.That(environment[FurionDefaults.PluginChannelTokenVariable]).IsEqualTo("channel-token");
    }

    /// <summary>
    /// 读取字典中必含的键
    /// </summary>
    /// <param name="environment">环境变量表</param>
    /// <param name="key">键名</param>
    /// <returns>键值</returns>
    private static async Task<string> AssertContainsKey(Dictionary<string, string> environment, string key)
    {
        var foundKey = environment.TryGetValue(key, out var value);
        await Assert.That(foundKey).IsTrue().Because($"expected key {key}.");
        return value!;
    }

    /// <summary>
    /// 启动长时间运行的辅助进程
    /// </summary>
    /// <returns>已启动的进程</returns>
    private static DiagnosticProcess StartLongLivingProcess()
    {
        var info = new ProcessStartInfo
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };

        if (OperatingSystem.IsWindows())
        {
            info.FileName = "ping";
            info.ArgumentList.Add("-n");
            info.ArgumentList.Add("120");
            info.ArgumentList.Add("127.0.0.1");
        }
        else
        {
            info.FileName = "sleep";
            info.ArgumentList.Add("120");
        }

        return DiagnosticProcess.Start(info) ?? throw new InvalidOperationException("Failed to start the helper process.");
    }

    /// <summary>
    /// 断言进程对象已释放
    /// </summary>
    /// <param name="process">待检查进程</param>
    private static async Task AssertProcessDisposed(DiagnosticProcess process)
    {
        await Assert.That(() => _ = process.ProcessName).Throws<InvalidOperationException>();
    }

    /// <summary>
    /// 断言回环端口已无活跃监听
    /// </summary>
    /// <remarks>
    /// 能复绑成功即说明端口上没有活跃监听套接口。
    /// Linux 上须开 ReuseAddress 放行测试自身连接的 TIME_WAIT，地址上仍有活跃监听时复绑照样失败。
    /// 子进程退出后释放有界延迟，轮询到复绑成功为止，超限才判失败。
    /// </remarks>
    /// <param name="port">待检查的回环端口</param>
    private static void AssertLoopbackPortHasNoListener(int port)
    {
        var started = TimeProvider.System.GetUtcNow();
        var deadline = started.AddSeconds(10);
        while (TimeProvider.System.GetUtcNow() < deadline)
        {
            TcpListener? listener = null;
            try
            {
                listener = new TcpListener(IPAddress.Loopback, port);
                if (!OperatingSystem.IsWindows())
                {
                    listener.Server.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
                }

                listener.Start();
                return;
            }
            catch (SocketException)
            {
                listener?.Stop();
                Thread.Sleep(100); // furion-wait-discipline-ignore: bounded backoff inside a 10s deadline loop | 为何有界: 等待有显式上限与取消令牌，超时即失败
            }
        }

        throw new InvalidOperationException($"Loopback port {port} still has an active listener after {TimeProvider.System.GetUtcNow() - started:ss\\.fff}s; the child process did not release the port.");
    }

    /// <summary>
    /// 判断回环端口当前能否建立 TCP 连接
    /// </summary>
    /// <param name="port">回环端口</param>
    /// <returns>在有界时间内连上返回真</returns>
    private static bool CanConnect(int port)
    {
        try
        {
            using var client = new TcpClient();
            var connect = client.ConnectAsync("127.0.0.1", port);
            if (!connect.Wait(TimeSpan.FromMilliseconds(300)))
            {
                return false;
            }

            return connect.IsCompletedSuccessfully;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    /// 判断给定标识的进程是否仍在运行
    /// </summary>
    /// <param name="pid">进程标识</param>
    /// <returns>进程已回收或不存在时为假</returns>
    private static bool ProcessIsRunning(int pid)
    {
        try
        {
            using var process = DiagnosticProcess.GetProcessById(pid);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// 读取进程的进程组标识
    /// </summary>
    /// <param name="pid">进程标识</param>
    /// <returns>进程组标识</returns>
    private static int ReadProcessGroupId(int pid)
    {
        var stat = File.ReadAllText("/proc/" + pid + "/stat");
        var close = stat.LastIndexOf(')');
        var fields = stat[(close + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        return int.Parse(fields[2]);
    }

    /// <summary>
    /// 尝试读取进程的进程组标识
    /// </summary>
    /// <param name="pid">进程标识</param>
    /// <param name="processGroupId">进程组标识</param>
    /// <returns>读到时为真</returns>
    private static bool TryReadProcessGroupId(int pid, out int processGroupId)
    {
        processGroupId = 0;
        try
        {
            var stat = File.ReadAllText("/proc/" + pid + "/stat");
            var close = stat.LastIndexOf(')');
            if (close < 0)
            {
                return false;
            }

            var fields = stat[(close + 1)..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 3 || !int.TryParse(fields[2], out processGroupId))
            {
                processGroupId = 0;
                return false;
            }

            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    /// <summary>
    /// 统计当前 ping 进程数量
    /// </summary>
    /// <returns>ping 进程数量</returns>
    private static int CountPingProcesses()
    {
        var processes = DiagnosticProcess.GetProcessesByName("ping");
        try
        {
            return processes.Length;
        }
        finally
        {
            foreach (var process in processes)
            {
                process.Dispose();
            }
        }
    }

    /// <summary>
    /// 终止基线之外的 ping 进程
    /// </summary>
    /// <param name="baselinePids">基线进程标识集合</param>
    private static void KillAddedPingProcesses(HashSet<int> baselinePids)
    {
        foreach (var process in DiagnosticProcess.GetProcessesByName("ping"))
        {
            try
            {
                if (!baselinePids.Contains(process.Id))
                {
                    process.Kill();
                }
            }
            catch (Exception exception) when (exception is InvalidOperationException or NotSupportedException)
            {
            }
            finally
            {
                process.Dispose();
            }
        }
    }

    /// <summary>
    /// 构造进程条目
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="port">主回环端口，默认 1</param>
    /// <returns>进程条目</returns>
    private static FurionExternalProcessEntry Entry(string pluginId, int port = 1) => new(pluginId, DiagnosticProcess.GetCurrentProcess(), port, NullLogger.Instance, NullLoggerFactory.Instance, TimeProvider.System, "test-token");

    /// <summary>
    /// 启动返回固定状态码的本地监听器
    /// </summary>
    /// <param name="status">按请求返回状态码与正文</param>
    /// <returns>已启动的监听器，释放即停止</returns>
    private static async Task<TestListener> StartListenerAsync(Func<HttpListenerRequest, HttpListenerResponse, (int Status, string Body)> status)
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        var listener = new HttpListener();
        listener.Prefixes.Add($"http://127.0.0.1:{port}/");
        listener.Start();
        var listenerCts = new CancellationTokenSource();
        _ = Task.Run(async () =>
        {
            try
            {
                while (!listenerCts.IsCancellationRequested && listener.IsListening)
                {
                    var context = await listener.GetContextAsync();
                    var (code, body) = status(context.Request, context.Response);
                    var bytes = Encoding.UTF8.GetBytes(body);
                    context.Response.StatusCode = code;
                    context.Response.ContentLength64 = bytes.Length;
                    await context.Response.OutputStream.WriteAsync(bytes, listenerCts.Token);
                    context.Response.Close();
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or HttpListenerException or ObjectDisposedException or InvalidOperationException)
            {
            }
        });
        return new TestListener(listener, port, listenerCts);
    }

    /// <summary>
    /// 构造进程型插件宿主
    /// </summary>
    /// <param name="factory">日志工厂，默认空，为空时新建记录工厂</param>
    /// <param name="bus">事件总线，默认空，为空表示事件桥缺席</param>
    /// <param name="timeProvider">时间提供器，默认空，为空时用系统时钟</param>
    /// <returns>进程型插件宿主</returns>
    private static FurionExternalProcessHost CreateHost(RecordingLoggerFactory? factory = null, FurionEventBus? bus = null, TimeProvider? timeProvider = null) =>
        new(new FakeEnvironment(), new FurionOptions(), factory ?? new RecordingLoggerFactory(), factory is null ? NullLogger<FurionExternalProcessHost>.Instance : new RecordingHostLogger(factory), new FurionProcessRuntimeObservation(new FurionProcessIoProbe()), bus, timeProvider);

    /// <summary>
    /// 从宿主内部表读取进程条目
    /// </summary>
    /// <param name="host">进程型插件宿主</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>进程条目</returns>
    private static FurionExternalProcessEntry FindEntry(FurionExternalProcessHost host, string pluginId)
    {
        var entries = (Dictionary<string, FurionExternalProcessEntry>)typeof(FurionExternalProcessHost)
            .GetField("_entries", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(host)!;
        lock (entries)
        {
            return entries[pluginId];
        }
    }

    /// <summary>
    /// 读取条目的终止互斥
    /// </summary>
    /// <param name="entry">进程条目</param>
    /// <returns>终止互斥</returns>
    private static SemaphoreSlim ReleaseGate(FurionExternalProcessEntry entry) =>
        (SemaphoreSlim)typeof(FurionExternalProcessEntry)
            .GetField("_releaseGate", BindingFlags.Instance | BindingFlags.NonPublic)!
            .GetValue(entry)!;

    /// <summary>
    /// 判断子进程是否仍存活
    /// </summary>
    /// <param name="processId">进程标识</param>
    /// <returns>仍存活返回真</returns>
    private static bool IsAlive(int processId)
    {
        try
        {
            using var process = DiagnosticProcess.GetProcessById(processId);
            return !process.HasExited;
        }
        catch (ArgumentException)
        {
            return false;
        }
    }

    /// <summary>
    /// 清理可能残留的子进程
    /// </summary>
    /// <param name="processId">进程标识</param>
    private static void KillIfAlive(int processId)
    {
        try
        {
            using var process = DiagnosticProcess.GetProcessById(processId);
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
        catch (Exception exception) when (exception is ArgumentException or InvalidOperationException)
        {
            _ = exception;
        }
    }

    /// <summary>
    /// 构造插件记录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="process">外部进程</param>
    private static FurionPluginRecord Record(string pluginId, FurionPluginProcess process) => new()
    {
        PluginId = pluginId,
        Manifest = new FurionPluginManifest { Id = pluginId, Name = "演示", Version = "1.0.0", Process = process },
        State = FurionPluginState.Enabled,
        InstallPath = Path.Combine(AppContext.BaseDirectory, "external-demo"),
        InstalledAtUtc = DateTimeOffset.UtcNow
    };

    /// <summary>
    /// 构造根槽进程型插件记录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>插件记录</returns>
    private static FurionPluginRecord RootRecord(string pluginId) => new()
    {
        PluginId = pluginId,
        Manifest = new FurionPluginManifest
        {
            Id = pluginId,
            Name = "演示",
            Version = "1.0.0",
            MountAt = FurionPluginMountSlot.Root,
            Process = Process(initialDelay: 0)
        },
        State = FurionPluginState.Enabled,
        InstallPath = Path.Combine(AppContext.BaseDirectory, "external-demo"),
        InstalledAtUtc = DateTimeOffset.UtcNow
    };

    /// <summary>
    /// 构造进程声明
    /// </summary>
    /// <param name="command">命令，默认空</param>
    /// <param name="args">命令参数，默认空</param>
    /// <param name="initialDelay">初始延迟，默认 0 秒</param>
    /// <param name="startupTimeout">启动超时，默认 15 秒</param>
    /// <param name="shutdownTimeout">关闭超时，默认 10 秒</param>
    /// <param name="outputBytesLimit">输出字节上限，默认 1048576 字节</param>
    /// <param name="shutdown">关闭方式，默认空</param>
    /// <param name="env">环境变量，默认空</param>
    /// <param name="healthPath">健康检查路径，默认 /furion-healthz</param>
    /// <param name="healthNull">健康声明为空，默认假</param>
    /// <param name="healthPort">健康检查端口，默认 MAIN_PORT</param>
    /// <param name="healthInterval">健康检查间隔，默认 1 秒</param>
    /// <param name="workingDirectory">工作目录，默认空</param>
    /// <param name="emptyPorts">端口列表为空，默认假</param>
    /// <param name="events">生命周期事件，默认空</param>
    /// <param name="preservePath">是否保留完整公开路径，默认假</param>
    private static FurionPluginProcess Process(IReadOnlyList<string>? command = null, IReadOnlyList<string>? args = null, int initialDelay = 0, int startupTimeout = 15, int shutdownTimeout = 10, int outputBytesLimit = 1024 * 1024, FurionPluginProcessShutdown? shutdown = null, IReadOnlyDictionary<string, string>? env = null, string healthPath = "/furion-healthz", bool healthNull = false, string healthPort = "MAIN_PORT", int healthInterval = 1, string? workingDirectory = null, bool emptyPorts = false, IReadOnlyList<string>? events = null, bool preservePath = false) => new()
    {
        Command = command ?? ["dotnet", "Furion.ExternalProcessDemo.dll"],
        Arguments = args ?? [],
        PreservePath = preservePath,
        EnvironmentVariables = env,
        WorkingDirectory = workingDirectory,
        StartupTimeoutSeconds = startupTimeout,
        ShutdownTimeoutSeconds = shutdownTimeout,
        OutputBytesLimit = outputBytesLimit,
        Health = healthNull ? null : new FurionPluginProcessHealth { Path = healthPath, Port = healthPort, InitialDelaySeconds = initialDelay, IntervalSeconds = healthInterval },
        Shutdown = shutdown,
        Ports = emptyPorts ? [] : [new FurionPluginProcessPort { Name = "MAIN_PORT" }],
        Events = events ?? []
    };

    /// <summary>
    /// 测试用宿主环境假实现
    /// </summary>
    /// <remarks>
    /// 内容根指向临时目录下的固定路径。
    /// 环境名固定为 <c>Testing</c>。
    /// 文件提供器用空实现。
    /// </remarks>
    private sealed class FakeEnvironment : IHostEnvironment
    {
        /// <inheritdoc />
        public string ApplicationName { get; set; } = "tests";

        /// <inheritdoc />
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();

        /// <inheritdoc />
        public string ContentRootPath { get; set; } = Path.Combine(Path.GetTempPath(), "furion-external-process-tests-" + Guid.NewGuid().ToString("N"));

        /// <inheritdoc />
        public string EnvironmentName { get; set; } = "Testing";
    }

    /// <summary>
    /// 捕获告警日志的日志工厂假实现
    /// </summary>
    /// <remarks>
    /// 只收录警告级日志到内存列表。
    /// </remarks>
    private sealed class RecordingLoggerFactory : ILoggerFactory
    {
        /// <summary>
        /// 已记录日志消息
        /// </summary>
        public ConcurrentQueue<string> Messages { get; } = new();

        /// <summary>
        /// 已记录告警
        /// </summary>
        public List<string> Warnings { get; } = [];

        /// <inheritdoc />
        public ILogger CreateLogger(string categoryName) => new RecordingLogger(this);

        /// <inheritdoc />
        public void AddProvider(ILoggerProvider provider)
        {
        }

        /// <inheritdoc />
        public void Dispose()
        {
        }

        /// <summary>
        /// 把告警转交给工厂收录的日志器
        /// </summary>
        /// <remarks>
        /// 只在警告级把消息写进工厂列表，其余级别丢弃。
        /// </remarks>
        /// <param name="owner">持有告警列表的日志工厂</param>
        private sealed class RecordingLogger(RecordingLoggerFactory owner) : ILogger
        {
            /// <inheritdoc />
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            /// <inheritdoc />
            public bool IsEnabled(LogLevel logLevel) => true;

            /// <inheritdoc />
            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            {
                var message = formatter(state, exception);
                owner.Messages.Enqueue(message);
                if (logLevel == LogLevel.Warning)
                {
                    owner.Warnings.Add(message);
                }
            }
        }
    }

    /// <summary>
    /// 把宿主告警转交工厂列表的日志器
    /// </summary>
    /// <remarks>
    /// 只在警告级把消息写进工厂列表，其余级别丢弃。
    /// </remarks>
    /// <param name="owner">持有告警列表的日志工厂</param>
    private sealed class RecordingHostLogger(RecordingLoggerFactory owner) : ILogger<FurionExternalProcessHost>
    {
        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
        {
            if (logLevel == LogLevel.Warning)
            {
                owner.Warnings.Add(formatter(state, exception));
            }
        }
    }

    /// <summary>
    /// 捕获中间件日志的日志器假实现
    /// </summary>
    /// <remarks>
    /// 把每条日志的格式化消息写入构造传入的列表。
    /// </remarks>
    /// <param name="entries">日志消息列表</param>
    private sealed class CapturingProxyLogger(List<string> entries) : ILogger<FurionExternalProcessProxyMiddleware>
    {
        /// <inheritdoc />
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        /// <inheritdoc />
        public bool IsEnabled(LogLevel logLevel) => true;

        /// <inheritdoc />
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) =>
            entries.Add(formatter(state, exception));
    }

    /// <summary>
    /// 固定客户端的 HTTP 客户端工厂替身
    /// </summary>
    /// <param name="handler">固定消息处理器</param>
    private sealed class StubHttpClientFactory(HttpMessageHandler handler) : IHttpClientFactory
    {
        /// <inheritdoc />
        public HttpClient CreateClient(string name) => new(handler);
    }

    /// <summary>
    /// 固定重定向响应的消息处理器替身
    /// </summary>
    /// <param name="location">重定向目标地址</param>
    private sealed class StubLocationHandler(string location) : HttpMessageHandler
    {
        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Redirect)
            {
                Content = new StringContent(string.Empty),
                Headers = { Location = new Uri(location) }
            });
    }

    /// <summary>
    /// 统计请求次数的回环 HTTP 监听器
    /// </summary>
    /// <remarks>
    /// 每个请求都回 200 并记一次计数。
    /// 等待方法等下一次请求到达。
    /// 释放即停止监听并关闭端口。
    /// </remarks>
    private sealed class CapturingListener : IDisposable
    {
        /// <summary>
        /// HTTP 监听器
        /// </summary>
        private readonly HttpListener _listener;

        /// <summary>
        /// 停止信号
        /// </summary>
        private readonly CancellationTokenSource _cts = new();

        /// <summary>
        /// 等待中的信号
        /// </summary>
        private readonly Queue<TaskCompletionSource> _waiters = new();

        /// <summary>
        /// 同步锁
        /// </summary>
        private readonly Lock _gate = new();

        /// <summary>
        /// 已缓冲未取走的请求数
        /// </summary>
        private int _buffered;

        /// <summary>
        /// 已收到请求数
        /// </summary>
        public int Received { get; private set; }

        /// <summary>
        /// 初始化并启动监听器
        /// </summary>
        /// <param name="listener">HTTP 监听器</param>
        /// <param name="port">回环端口</param>
        private CapturingListener(HttpListener listener, int port)
        {
            _listener = listener;
            Port = port;
            _ = RunLoopAsync();
        }

        /// <summary>
        /// 回环端口
        /// </summary>
        public int Port { get; }

        /// <summary>
        /// 启动一个计数监听器
        /// </summary>
        /// <returns>已启动的监听器</returns>
        public static CapturingListener Start()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            var listener = new HttpListener();
            listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            listener.Start();
            return new CapturingListener(listener, port);
        }

        /// <summary>
        /// 等待下一个请求
        /// </summary>
        /// <param name="cancellationToken">取消令牌</param>
        public Task WaitForNextAsync(CancellationToken cancellationToken)
        {
            lock (_gate)
            {
                if (_buffered > 0)
                {
                    _buffered--;
                    return Task.CompletedTask;
                }

                var source = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _waiters.Enqueue(source);
                return source.Task.WaitAsync(cancellationToken);
            }
        }

        /// <summary>
        /// 接收请求并计数
        /// </summary>
        private async Task RunLoopAsync()
        {
            while (!_cts.IsCancellationRequested)
            {
                HttpListenerContext context;
                try
                {
                    context = await _listener.GetContextAsync();
                }
                catch (Exception ex) when (ex is OperationCanceledException or HttpListenerException or ObjectDisposedException or InvalidOperationException)
                {
                    return;
                }

                context.Response.StatusCode = 200;
                context.Response.Close();
                lock (_gate)
                {
                    Received++;
                    if (_waiters.Count > 0)
                    {
                        _waiters.Dequeue().SetResult();
                    }
                    else
                    {
                        _buffered++;
                    }
                }
            }
        }

        /// <inheritdoc />
        public void Dispose()
        {
            _cts.Cancel();
            _listener.Stop();
            _listener.Close();
            _cts.Dispose();
        }
    }

    /// <summary>
    /// 包裹回环监听器并随释放停止的句柄
    /// </summary>
    /// <remarks>
    /// 只持有引用，释放时取消接收循环并关闭监听器。
    /// </remarks>
    /// <param name="listener">已启动的 HTTP 监听器</param>
    /// <param name="port">监听器占用的回环端口</param>
    /// <param name="cancellation">停止后台接收循环的信号</param>
    private sealed class TestListener(HttpListener listener, int port, CancellationTokenSource cancellation) : IDisposable
    {
        /// <summary>
        /// 回环端口
        /// </summary>
        public int Port { get; } = port;

        /// <inheritdoc />
        public void Dispose()
        {
            cancellation.Cancel();
            listener.Stop();
            listener.Close();
            cancellation.Dispose();
        }
    }

    /// <summary>
    /// 事件桥声明并转发的测试事件
    /// </summary>
    /// <remarks>
    /// 列在插件声明的事件清单里。
    /// </remarks>
    private sealed record MatchEvent;

    /// <summary>
    /// 插件未声明的测试事件
    /// </summary>
    /// <remarks>
    /// 不在插件声明的事件清单里。
    /// 默认不转发，声明通配符事件后才转发。
    /// </remarks>
    private sealed record OtherEvent;
}
