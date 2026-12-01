// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;
using Furion.Plugins.Registry.Events;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件激活失败时的隔离错误码前缀
/// </summary>
/// <remarks>
/// 插件激活期抛出的域异常只写业务短码，隔离事件里的码必须带归属插件前缀。
/// </remarks>
public sealed class FurionPluginQuarantineCodeTests
{
    /// <summary>
    /// 测试插件标识
    /// </summary>
    private const string PluginId = "quarantine-code";

    /// <summary>
    /// 验证激活期域异常使隔离事件带完整错误码
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Activate_PluginThrowsDomainException_QuarantinesWithPrefixedCode(CancellationToken cancellationToken)
    {
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            var snippets = Path.Combine(directory, "snippets");
            Directory.CreateDirectory(snippets);
            File.WriteAllText(Path.Combine(snippets, "Plugin.cs"), """
                using System;
                using System.Threading;
                using System.Threading.Tasks;
                using Furion;
                using Furion.Plugins.Registry;

                public sealed class QuotaExceededException : FurionException
                {
                    public QuotaExceededException() : base("quota.exceeded", "The quota of the plugin is exhausted.")
                    {
                    }
                }

                public sealed class QuotaPlugin : IFurionPlugin
                {
                    public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => throw new QuotaExceededException();

                    public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
                }
                """);
            File.Copy(typeof(IFurionPlugin).Assembly.Location, Path.Combine(directory, "Furion.Abstractions.dll"));
            var entry = FurionTestPluginCompiler.Compile(directory, PluginId, ["snippets/**"]);

            using var furionApp = TestHelpers.CreateApp();
            var bus = furionApp.App.Services.GetRequiredService<FurionEventBus>();
            FurionPluginQuarantinedEvent? quarantine = null;
            using var subscription = bus.Subscribe<FurionPluginQuarantinedEvent>((payload, _) =>
            {
                quarantine = payload;
                return Task.CompletedTask;
            }, FurionDefaults.BrainId);

            using var package = CreatePackage(directory, entry);
            var chain = await furionApp.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

            await Assert.That((await Assert.That(chain).HasSingleItem())!.State).IsEqualTo(FurionPluginState.Failed);
            await TestWait.WaitUntilAsync(() => quarantine is not null, TimeSpan.FromSeconds(120), cancellationToken);
            await Assert.That(quarantine).IsNotNull();
            await Assert.That(quarantine!.ReasonCode).IsEqualTo(PluginId + ".quota.exceeded");
            await Assert.That(quarantine.Phase).IsEqualTo(FurionDefaults.WatchdogStartupPhase);
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 构建含编译产物与清单的插件包
    /// </summary>
    /// <remarks>
    /// 返回的流由调用方释放。
    /// </remarks>
    /// <param name="directory">插件目录，清单与入口程序集在此</param>
    /// <param name="entry">入口程序集文件名</param>
    /// <returns>包流</returns>
    private static MemoryStream CreatePackage(string directory, string entry)
    {
        var manifest = TestHelpers.Manifest(PluginId, entry: entry);
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(zip, FurionDefaults.ManifestFileName, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(manifest)));
            WriteEntry(zip, entry, File.ReadAllBytes(Path.Combine(directory, entry)));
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
