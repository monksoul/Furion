// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件激活顺序测试
/// </summary>
/// <remarks>
/// 入口 StartAsync 必须先于插件托管服务启动。
/// 夹具后台服务在启动时检查入口的 started.txt 标记，先于入口启动就写 before-entry。
/// </remarks>
public sealed class FurionPluginStartOrderTests
{
    /// <summary>
    /// 夹具插件程序集名
    /// </summary>
    private const string EntryAssembly = "Furion.TestPlugin.dll";

    /// <summary>
    /// 插件包内随入口程序集一起装载的依赖程序集名
    /// </summary>
    private static readonly string[] s_bundleFiles =
    [
        EntryAssembly,
        "Furion.TestPlugin.deps.json",
        "Furion.TestPlugin.Dependency.dll"
    ];

    /// <summary>
    /// 验证入口 StartAsync 先于托管服务启动
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task Install_HostedServicesStartAfterEntryStart(CancellationToken cancellationToken)
    {
        var pluginId = "start-order";
        using var app = TestHelpers.CreateApp();
        await app.StartAsync(cancellationToken: cancellationToken);
        using var package = CreatePackage(pluginId);

        await app.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = true }, cancellationToken);

        var installPath = app.Registry.Find(pluginId)!.InstallPath;
        var marker = Path.Combine(installPath, "hosted-started.txt");
        await Assert.That(File.Exists(marker)).IsTrue().Because("the fixture hosted service never wrote its start marker");
        await Assert.That(File.ReadAllText(marker)).IsEqualTo("after-entry");
    }

    /// <summary>
    /// 验证激活失败时回滚释放抛异常不掩盖原始启动失败
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task FailedActivation_StopThrows_OriginalFailureSurvives(CancellationToken cancellationToken)
    {
        var pluginId = "rollback-order";
        using var app = TestHelpers.CreateApp();
        await app.StartAsync(cancellationToken: cancellationToken);
        using var package = CreatePackage(pluginId);
        await app.Registry.InstallAsync(package, new FurionInstallOptions { ActivateAfterInstall = false }, cancellationToken);

        var installPath = app.Registry.Find(pluginId)!.InstallPath;
        File.WriteAllText(Path.Combine(installPath, "fail-marker"), "1");
        File.WriteAllText(Path.Combine(installPath, "stop-fail-marker"), "1");

        var records = await app.Registry.EnableAsync(pluginId, cancellationToken);
        var failed = (await Assert.That(records).HasSingleItem())!;
        await Assert.That(failed.State).IsEqualTo(FurionPluginState.Failed);
        await Assert.That(failed.Failure).Contains("fail-marker present");
        await Assert.That(failed.Failure).DoesNotContain("stop-fail-marker present");
    }

    /// <summary>
    /// 用真实插件程序集打出插件包
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>包流</returns>
    private static MemoryStream CreatePackage(string pluginId)
    {
        var manifest = new FurionPluginManifest
        {
            Id = pluginId,
            Name = pluginId,
            Version = "1.0.0",
            Entry = EntryAssembly
        };
        var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(zip, FurionDefaults.ManifestFileName, Encoding.UTF8.GetBytes(JsonSerializer.Serialize(manifest)));
            foreach (var file in s_bundleFiles)
            {
                WriteEntry(zip, file, File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, file)));
            }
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
