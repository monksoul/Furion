// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 请求在飞时卸载带请求体模型的插件
/// </summary>
/// <remarks>
/// 卸载会清理进程级缓存，与在飞请求并发时不得返回服务端错误。
/// 装载上下文仍须在回收窗口内释放。
/// </remarks>
public sealed class FurionControllerBodyPluginConcurrencyTests
{
    /// <summary>
    /// 插件标识
    /// </summary>
    private const string PluginId = "body-concurrency";

    /// <summary>
    /// 探针端点地址
    /// </summary>
    private const string ProbeUrl = "/furion/body-concurrency/Probe/body";

    /// <summary>
    /// 在飞请求与卸载并发时无服务端错误且装载上下文回收
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Uninstall_WhileBodyRequestsInFlight_ReturnsNoServerErrorAndReclaims(CancellationToken cancellationToken)
    {
        await using var host = await PluginHttpTestHost.StartAsync(cancellationToken);
        host.Client.Timeout = TimeSpan.FromSeconds(5);
        var staging = TestHelpers.CreateTempDirectory();
        try
        {
            var entry = CompilePlugin(staging);
            var pluginHost = host.App.Services.GetRequiredService<IFurionPluginHost>();
            using var package = CreatePackage(staging, entry);
            var record = (await Assert.That(await host.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken)).HasSingleItem())!;
            await Assert.That(record.State).IsEqualTo(FurionPluginState.Enabled);
            var loadContext = FurionViewsPluginTestHost.CaptureLoadContext(pluginHost, PluginId);
            await WaitForEndpointAsync(host.Client, cancellationToken);

            var stop = 0;
            var statuses = new ConcurrentBag<HttpStatusCode>();
            var workers = Enumerable.Range(0, 8).Select(_ => Task.Run(async () =>
            {
                while (Volatile.Read(ref stop) == 0)
                {
                    try
                    {
                        using var content = new StringContent("{\"name\":\"probe\",\"count\":1}", Encoding.UTF8, "application/json");
                        using var response = await host.Client.PostAsync(ProbeUrl, content, cancellationToken);
                        statuses.Add(response.StatusCode);
                    }
                    catch (HttpRequestException)
                    {
                        statuses.Add(HttpStatusCode.ServiceUnavailable);
                    }
                    catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
                    {
                        statuses.Add(HttpStatusCode.RequestTimeout);
                    }
                }
            }, cancellationToken)).ToArray();

            await Task.Delay(300, cancellationToken);
            await host.Registry.UninstallAsync(PluginId, null, cancellationToken);
            await host.Registry.DrainReclamationsAsync(PluginId, cancellationToken);
            Volatile.Write(ref stop, 1);
            await Task.WhenAll(workers).WaitAsync(TimeSpan.FromSeconds(20), cancellationToken);

            await Assert.That(statuses).DoesNotContain(static status => (int)status >= 500);
            await Assert.That(host.Registry.IsInstalled(PluginId)).IsFalse();
            await Assert.That(host.Registry.PendingRestarts).DoesNotContain(static restart => restart.PluginId == PluginId);
            await Assert.That(Directory.Exists(record.InstallPath)).IsFalse();

            var deadline = Environment.TickCount64 + (long)TimeSpan.FromSeconds(20).TotalMilliseconds;
            while (loadContext.IsAlive && Environment.TickCount64 < deadline)
            {
                TestHelpers.ForceFullCollection();
                if (!loadContext.IsAlive)
                {
                    break;
                }

                await Task.Delay(200, cancellationToken);
            }

            await Assert.That(loadContext.IsAlive).IsFalse().Because("The load context was not collected after uninstall with in-flight requests.");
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
    /// <returns>入口程序集文件名</returns>
    private static string CompilePlugin(string staging)
    {
        var snippets = Path.Combine(staging, "snippets");
        Directory.CreateDirectory(snippets);
        File.WriteAllText(Path.Combine(snippets, "ProbePlugin.cs"), """
            using System.Threading;
            using System.Threading.Tasks;
            using Furion.Plugins.Registry;

            namespace BodyConcurrencyPlugin;

            public sealed class ProbePlugin : IFurionPlugin
            {
                public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;

                public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
            }
            """);
        File.WriteAllText(Path.Combine(snippets, "ProbeController.cs"), """
            using System.ComponentModel.DataAnnotations;
            using Furion.Hosting.Mvc;
            using Microsoft.AspNetCore.Mvc;

            namespace BodyConcurrencyPlugin;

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
            """);
        File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(staging, "Furion.Abstractions.dll"), true);
        return FurionTestPluginCompiler.Compile(staging, PluginId, ["snippets/*.cs"]);
    }

    /// <summary>
    /// 限时重发请求直到端点就绪
    /// </summary>
    /// <param name="client">HTTP 客户端</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>完成等待的任务</returns>
    private static async Task WaitForEndpointAsync(HttpClient client, CancellationToken cancellationToken)
    {
        for (var attempt = 0; attempt < 50; attempt++)
        {
            using var content = new StringContent("{\"name\":\"probe\",\"count\":1}", Encoding.UTF8, "application/json");
            using var response = await client.PostAsync(ProbeUrl, content, cancellationToken);
            if (response.StatusCode != HttpStatusCode.NotFound)
            {
                return;
            }

            await Task.Delay(100, cancellationToken);
        }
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
        var zipEntry = zip.CreateEntry(path);
        using var target = zipEntry.Open();
        target.Write(content, 0, content.Length);
    }
}
