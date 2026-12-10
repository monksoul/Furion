// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件生成链接后新装插件端点可用的测试
/// </summary>
public sealed class FurionPluginHostEndpointDataSourceTests
{
    /// <summary>
    /// 生成链接的插件标识
    /// </summary>
    private const string LinkPluginId = "link-probe";

    /// <summary>
    /// 后装载插件标识
    /// </summary>
    private const string PingPluginId = "ping-probe";

    /// <summary>
    /// 插件入口源码
    /// </summary>
    private const string EntrySource = """
        using System.Threading;
        using System.Threading.Tasks;
        using Furion.Plugins.Registry;

        namespace ProbePlugin;

        public sealed class ProbePlugin : IFurionPlugin
        {
            public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;

            public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
        }
        """;

    /// <summary>
    /// 用 <c>CreatedAtAction</c> 生成链接的动作源码
    /// </summary>
    private const string LinkSource = """
        using Microsoft.AspNetCore.Mvc;
        using Furion.Hosting.Mvc;

        namespace ProbePlugin;

        public sealed class ProbeModel
        {
            public int Count { get; set; }
        }

        [FurionController]
        public sealed class ProbeController : ControllerBase
        {
            [HttpPost("body")]
            public IActionResult Post([FromBody] ProbeModel payload)
                => CreatedAtAction(nameof(Get), new { id = payload.Count }, payload);

            [HttpGet("{id:int}")]
            public ProbeModel Get(int id) => new() { Count = id };
        }
        """;

    /// <summary>
    /// 返回固定文本的动作源码
    /// </summary>
    private const string PingSource = """
        using Microsoft.AspNetCore.Mvc;
        using Furion.Hosting.Mvc;

        namespace ProbePlugin;

        [FurionController]
        public sealed class ProbeController
        {
            [HttpGet("ping")]
            public string Ping() => "pong";
        }
        """;

    /// <summary>
    /// 验证生成链接后装载插件的端点可以进入路由
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Install_AfterLinkGeneration_RoutesNewPluginEndpoints(CancellationToken cancellationToken)
    {
        await using var host = await PluginHttpTestHost.StartAsync(cancellationToken);
        var linkStaging = TestHelpers.CreateTempDirectory();
        var pingStaging = TestHelpers.CreateTempDirectory();
        try
        {
            var linkEntry = CompilePlugin(linkStaging, LinkPluginId, LinkSource);
            await InstallAsync(host, LinkPluginId, linkStaging, linkEntry, cancellationToken);

            using (var response = await PostWhenReadyAsync(host.Client, "/furion/link-probe/Probe/body", """{"count":1}""", cancellationToken))
            {
                await Assert.That(response.StatusCode).IsEqualTo(HttpStatusCode.Created);
            }

            await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);

            var pingEntry = CompilePlugin(pingStaging, PingPluginId, PingSource);
            await InstallAsync(host, PingPluginId, pingStaging, pingEntry, cancellationToken);

            var status = await GetWhenReadyAsync(host.Client, "/furion/ping-probe/Probe/ping", cancellationToken);
            await Assert.That(status).IsEqualTo(HttpStatusCode.OK)
                .Because("The plugin installed after link generation must still publish its endpoints to host routing.");
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(linkStaging);
            TestHelpers.TryDeleteDirectory(pingStaging);
        }
    }

    /// <summary>
    /// 把插件源码编译成入口程序集
    /// </summary>
    /// <param name="staging">暂存目录</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="source">控制器源码</param>
    /// <returns>入口程序集文件名</returns>
    private static string CompilePlugin(string staging, string pluginId, string source)
    {
        var snippets = Path.Combine(staging, "snippets");
        Directory.CreateDirectory(snippets);
        File.WriteAllText(Path.Combine(snippets, "ProbeController.cs"), source);
        File.WriteAllText(Path.Combine(snippets, "ProbePlugin.cs"), EntrySource);
        File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(staging, "Furion.Abstractions.dll"), true);
        return FurionTestPluginCompiler.Compile(staging, pluginId, ["snippets/*.cs"]);
    }

    /// <summary>
    /// 安装插件并等待激活完成
    /// </summary>
    /// <param name="host">测试宿主</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="staging">暂存目录</param>
    /// <param name="entry">入口程序集文件名</param>
    /// <param name="cancellationToken">取消令牌</param>
    private static async Task InstallAsync(PluginHttpTestHost host, string pluginId, string staging, string entry, CancellationToken cancellationToken)
    {
        var manifest = TestHelpers.Manifest(pluginId, entry: entry);
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(zip, "furion-plugin.json", Encoding.UTF8.GetBytes(JsonSerializer.Serialize(manifest)));
            WriteEntry(zip, entry, File.ReadAllBytes(Path.Combine(staging, entry)));
            WriteEntry(zip, "Furion.Abstractions.dll", File.ReadAllBytes(typeof(IFurionPlugin).Assembly.Location));
        }

        stream.Position = 0;
        var records = await host.Registry.InstallAsync(stream, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);
        var record = (await Assert.That(records).HasSingleItem())!;
        await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
    }

    /// <summary>
    /// 限时发送请求直到端点就绪
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="url">端点地址</param>
    /// <param name="jsonBody">JSON 请求体</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>最后一次响应</returns>
    private static async Task<HttpResponseMessage> PostWhenReadyAsync(HttpClient client, string url, string jsonBody, CancellationToken cancellationToken)
    {
        HttpResponseMessage? response = null;
        for (var attempt = 0; attempt < 50; attempt++)
        {
            response?.Dispose();
            using var content = new StringContent(jsonBody, Encoding.UTF8, "application/json");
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
    /// 限时发送请求直到端点就绪
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="url">端点地址</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>最后一次响应状态码</returns>
    private static async Task<HttpStatusCode> GetWhenReadyAsync(HttpClient client, string url, CancellationToken cancellationToken)
    {
        var status = HttpStatusCode.NotFound;
        for (var attempt = 0; attempt < 100; attempt++)
        {
            using var response = await client.GetAsync(url, cancellationToken);
            status = response.StatusCode;
            if (status == HttpStatusCode.OK)
            {
                return status;
            }

            await Task.Delay(100, cancellationToken);
        }

        return status;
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
