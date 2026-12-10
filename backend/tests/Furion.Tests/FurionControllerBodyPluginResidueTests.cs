// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using System.IO.Compression;
using System.Net;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 带请求体数据传输对象的插件控制器卸载残留测试
/// </summary>
/// <remarks>
/// 卸载成功的判据是安装目录删除、待重启无记录、装载上下文被回收。
/// 简单参数与带验证特性的简单参数作为对照，装载上下文同样必须回收。
/// 回收等待上限 20 秒，超时即失败。
/// </remarks>
public sealed class FurionControllerBodyPluginResidueTests
{
    /// <summary>
    /// 插件标识
    /// </summary>
    private const string PluginId = "body-probe";

    /// <summary>
    /// 探针端点地址
    /// </summary>
    private const string ProbeUrl = "/furion/body-probe/Probe/body";

    /// <summary>
    /// 插件入口源码
    /// </summary>
    private const string PluginSource = """
        using System.Threading;
        using System.Threading.Tasks;
        using Furion.Plugins.Registry;

        namespace BodyProbePlugin;

        public sealed class ProbePlugin : IFurionPlugin
        {
            public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;

            public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
        }
        """;

    /// <summary>
    /// 带请求体数据传输对象的动作源码
    /// </summary>
    private const string BodySource = """
        using Microsoft.AspNetCore.Mvc;
        using System.ComponentModel.DataAnnotations;
        using Furion.Hosting.Mvc;

        namespace BodyProbePlugin;

        public sealed class ProbeModel
        {
            [Required]
            public string? Name { get; set; }

            public int Count { get; set; }
        }

        [FurionController]
        public sealed class ProbeController
        {
            [HttpPost("body")]
            public string Post([FromBody] ProbeModel payload) => payload.Name ?? string.Empty;
        }
        """;

    /// <summary>
    /// 简单参数动作源码
    /// </summary>
    private const string SimpleSource = """
        using Microsoft.AspNetCore.Mvc;
        using Furion.Hosting.Mvc;

        namespace BodyProbePlugin;

        [FurionController]
        public sealed class ProbeController
        {
            [HttpPost("body")]
            public string Post(int count) => count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        """;

    /// <summary>
    /// 带绑定验证特性的简单参数动作源码
    /// </summary>
    private const string BindRequiredSource = """
        using Microsoft.AspNetCore.Mvc;
        using Microsoft.AspNetCore.Mvc.ModelBinding;
        using Furion.Hosting.Mvc;

        namespace BodyProbePlugin;

        [FurionController]
        public sealed class ProbeController
        {
            [HttpPost("body")]
            public string Post([BindRequired] int count) => count.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }
        """;

    /// <summary>
    /// 用 <c>CreatedAtAction</c> 生成链接的动作源码
    /// </summary>
    private const string CreatedAtActionSource = """
        using Microsoft.AspNetCore.Mvc;
        using Furion.Hosting.Mvc;

        namespace BodyProbePlugin;

        public sealed class ProbeModel
        {
            public string? Name { get; set; }

            public int Count { get; set; }
        }

        [FurionController]
        public sealed class ProbeController : ControllerBase
        {
            [HttpPost("body")]
            public IActionResult Post([FromBody] ProbeModel payload)
                => CreatedAtAction(nameof(Get), new { id = payload.Count }, payload);

            [HttpGet("{id:int}")]
            public ProbeModel Get(int id) => new() { Name = "probe", Count = id };
        }
        """;

    /// <summary>
    /// 验证请求体数据传输对象卸载后两轮均零残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_AfterBodyDtoRequest_LeavesZeroResidueTwice(CancellationToken cancellationToken)
    {
        await using var host = await PluginHttpTestHost.StartAsync(cancellationToken);
        var staging = TestHelpers.CreateTempDirectory();
        try
        {
            var entry = CompilePlugin(staging, BodySource);
            for (var cycle = 0; cycle < 2; cycle++)
            {
                var installPath = await InstallAndPostAsync(host, staging, entry, ProbeUrl, """{"name":"probe","count":1}""", cancellationToken);
                await AssertUninstalledAsync(host, installPath, cancellationToken);
            }
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(staging);
        }
    }

    /// <summary>
    /// 验证 <c>CreatedAtAction</c> 生成链接的请求卸载后零残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_AfterCreatedAtActionRequest_LeavesZeroResidue(CancellationToken cancellationToken)
    {
        await using var host = await PluginHttpTestHost.StartAsync(cancellationToken, configureLogging: static logging =>
        {
            logging.AddSimpleConsole();
            logging.SetMinimumLevel(LogLevel.Error);
        });
        var staging = TestHelpers.CreateTempDirectory();
        try
        {
            var entry = CompilePlugin(staging, CreatedAtActionSource);
            var installPath = await InstallAndPostAsync(host, staging, entry, ProbeUrl, """{"name":"probe","count":1}""", cancellationToken, HttpStatusCode.Created);
            await AssertUninstalledAsync(host, installPath, cancellationToken);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(staging);
        }
    }

    /// <summary>
    /// 验证简单参数卸载后零残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_AfterSimpleParameterRequest_LeavesZeroResidue(CancellationToken cancellationToken)
    {
        await using var host = await PluginHttpTestHost.StartAsync(cancellationToken);
        var staging = TestHelpers.CreateTempDirectory();
        try
        {
            var entry = CompilePlugin(staging, SimpleSource);
            var installPath = await InstallAndPostAsync(host, staging, entry, ProbeUrl + "?count=3", jsonBody: null, cancellationToken);
            await AssertUninstalledAsync(host, installPath, cancellationToken);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(staging);
        }
    }

    /// <summary>
    /// 验证带绑定验证特性的简单参数卸载后零残留
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_AfterBindRequiredParameterRequest_LeavesZeroResidue(CancellationToken cancellationToken)
    {
        await using var host = await PluginHttpTestHost.StartAsync(cancellationToken);
        var staging = TestHelpers.CreateTempDirectory();
        try
        {
            var entry = CompilePlugin(staging, BindRequiredSource);
            var installPath = await InstallAndPostAsync(host, staging, entry, ProbeUrl + "?count=3", jsonBody: null, cancellationToken);
            await AssertUninstalledAsync(host, installPath, cancellationToken);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(staging);
        }
    }

    /// <summary>
    /// 把插件源码编译成入口程序集
    /// </summary>
    /// <param name="staging">暂存目录</param>
    /// <param name="source">控制器源码</param>
    /// <returns>入口程序集文件名</returns>
    private static string CompilePlugin(string staging, string source)
    {
        var snippets = Path.Combine(staging, "snippets");
        Directory.CreateDirectory(snippets);
        File.WriteAllText(Path.Combine(snippets, "ProbeController.cs"), source);
        File.WriteAllText(Path.Combine(snippets, "ProbePlugin.cs"), PluginSource);
        File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(staging, "Furion.Abstractions.dll"), true);
        return FurionTestPluginCompiler.Compile(staging, PluginId, ["snippets/*.cs"]);
    }

    /// <summary>
    /// 安装插件、等待端点就绪、发一次请求并返回安装目录
    /// </summary>
    /// <param name="host">测试宿主</param>
    /// <param name="staging">暂存目录</param>
    /// <param name="entry">入口程序集文件名</param>
    /// <param name="requestPath">请求路径</param>
    /// <param name="jsonBody">JSON 请求体，空表示无请求体</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <param name="expectedStatus">期望响应状态码，默认 <see cref="HttpStatusCode.OK" /></param>
    /// <returns>安装目录</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task<string> InstallAndPostAsync(PluginHttpTestHost host, string staging, string entry, string requestPath, string? jsonBody, CancellationToken cancellationToken, HttpStatusCode expectedStatus = HttpStatusCode.OK)
    {
        using var package = CreatePackage(staging, entry);
        var record = (await Assert.That(await host.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken)).HasSingleItem())!;
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);

        using var response = await PostWhenReadyAsync(host.Client, requestPath, jsonBody, cancellationToken);
        await Assert.That(response.StatusCode).IsEqualTo(expectedStatus);
        return record.InstallPath;
    }

    /// <summary>
    /// 限时重发请求直到端点就绪
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="url">端点地址</param>
    /// <param name="jsonBody">JSON 请求体，空表示无请求体</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>最后一次响应</returns>
    private static async Task<HttpResponseMessage> PostWhenReadyAsync(HttpClient client, string url, string? jsonBody, CancellationToken cancellationToken)
    {
        HttpResponseMessage? response = null;
        for (var attempt = 0; attempt < 50; attempt++)
        {
            response?.Dispose();
            using var content = jsonBody is null ? null : new StringContent(jsonBody, Encoding.UTF8, "application/json");
            response = await client.PostAsync(url, content, cancellationToken);
            if (response.StatusCode != HttpStatusCode.NotFound)
            {
                return response;
            }

            await Task.Delay(100, cancellationToken);
        }

        return response!;
    }

    /// <summary>
    /// 卸载插件后断言安装目录、待重启与上下文均清理
    /// </summary>
    /// <remarks>
    /// 目录删除可能延迟到周期清理，等待窗口有界。
    /// </remarks>
    /// <param name="host">测试宿主</param>
    /// <param name="installPath">安装目录</param>
    /// <param name="cancellationToken">取消令牌</param>
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static async Task AssertUninstalledAsync(PluginHttpTestHost host, string installPath, CancellationToken cancellationToken)
    {
        var pluginHost = host.App.Services.GetRequiredService<IFurionPluginHost>();
        var loadContext = FurionViewsPluginTestHost.CaptureLoadContext(pluginHost, PluginId);

        TestHelpers.ForceFullCollection();
        await host.Registry.UninstallAsync(PluginId, null, cancellationToken);
        var cleanupDeadline = Environment.TickCount64 + (long)TimeSpan.FromSeconds(20).TotalMilliseconds;
        while (Environment.TickCount64 < cleanupDeadline)
        {
            TestHelpers.ForceFullCollection();
            await host.Registry.DrainReclamationsAsync(PluginId, cancellationToken);
            if (!Directory.Exists(installPath))
            {
                break;
            }

            await Task.Delay(100, cancellationToken);
        }

        await Assert.That(host.Registry.IsInstalled(PluginId)).IsFalse();
        await Assert.That(host.Registry.PendingRestarts).DoesNotContain(static restart => restart.PluginId == PluginId);
        await Assert.That(Directory.Exists(installPath)).IsFalse().Because("Install path should be removed after uninstall or its deferred cleanup should finish within the bounded wait.");

        var deadline = Environment.TickCount64 + (long)TimeSpan.FromSeconds(20).TotalMilliseconds;
        var delay = 100;
        while (loadContext.IsAlive && Environment.TickCount64 < deadline)
        {
            TestHelpers.ForceFullCollection();
            if (!loadContext.IsAlive)
            {
                break;
            }

            await Task.Delay(delay, cancellationToken);
            delay = Math.Min(delay * 2, 1000);
        }

        await Assert.That(loadContext.IsAlive).IsFalse().Because($"The load context of plugin {PluginId} was not collected after uninstall.");
    }

    /// <summary>
    /// 构建含清单、入口程序集与共享契约的插件包
    /// </summary>
    /// <param name="staging">暂存目录</param>
    /// <param name="entry">入口程序集文件名</param>
    /// <returns>包流</returns>
    private static MemoryStream CreatePackage(string staging, string entry)
    {
        var manifest = TestHelpers.Manifest(PluginId, entry: entry);
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(zip, FurionDefaults.ManifestFileName, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(manifest)));
            WriteEntry(zip, entry, File.ReadAllBytes(Path.Combine(staging, entry)));
            WriteEntry(zip, "Furion.Abstractions.dll", File.ReadAllBytes(typeof(IFurionPlugin).Assembly.Location));
        }

        stream.Position = 0;
        return stream;
    }

    /// <summary>
    /// 写入包条目
    /// </summary>
    /// <param name="zip">包归档</param>
    /// <param name="path">条目路径</param>
    /// <param name="content">条目字节</param>
    private static void WriteEntry(ZipArchive zip, string path, byte[] content)
    {
        var entry = zip.CreateEntry(path);
        using var target = entry.Open();
        target.Write(content, 0, content.Length);
    }
}
