// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Sandbox.Controllers;
using Furion.Sandbox.Models;
using Microsoft.AspNetCore.Mvc;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 插件清单文件读取接口测试
/// </summary>
public sealed class FurionSandboxPluginManifestTests
{
    /// <summary>
    /// 验证清单接口返回基础清单与多语言覆盖文件原文
    /// </summary>
    [Test]
    public async Task Manifest_ReturnsBaseAndLocalizedFiles()
    {
        var root = Directory.CreateTempSubdirectory("furion-sandbox-manifest-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(root, FurionDefaults.ManifestFileName), "{\"id\":\"demo\"}");
            File.WriteAllText(Path.Combine(root, "furion-plugin.zh-CN.json"), "{\"name\":\"示例\"}");
            var manifest = new FurionPluginManifest { Id = "demo", Name = "Demo", Version = "1.0.0" };
            var record = MakeRecord("demo", manifest, root);
            var controller = new PluginsController(
                new StubPluginAdministration { RunningRecords = [record], InstalledIds = ["demo"] },
                new StubManifestLocalizer { AvailableCultures = ["zh-CN"] },
                new StubHttpContextAccessor());

            var result = controller.Manifest("demo");

            var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value)
                .IsTypeOf<FurionSandboxPluginManifest>())!;
            await Assert.That(body.PluginId).IsEqualTo("demo");
            await Assert.That(body.Documents.Count).IsEqualTo(2);
            await Assert.That(body.Documents[0].FileName).IsEqualTo(FurionDefaults.ManifestFileName);
            await Assert.That(body.Documents[0].Culture).IsNull();
            await Assert.That(body.Documents[0].Content).IsEqualTo("{\"id\":\"demo\"}");
            await Assert.That(body.Documents[1].FileName).IsEqualTo("furion-plugin.zh-CN.json");
            await Assert.That(body.Documents[1].Culture).IsEqualTo("zh-CN");
            await Assert.That(body.Documents[1].Content).IsEqualTo("{\"name\":\"示例\"}");
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// 验证安装目录没有清单文件时返回空文档列表
    /// </summary>
    [Test]
    public async Task Manifest_MissingFiles_ReturnsEmptyDocuments()
    {
        var root = Directory.CreateTempSubdirectory("furion-sandbox-manifest-empty-").FullName;
        try
        {
            var manifest = new FurionPluginManifest { Id = "empty", Name = "Empty", Version = "1.0.0" };
            var controller = new PluginsController(
                new StubPluginAdministration { RunningRecords = [MakeRecord("empty", manifest, root)], InstalledIds = ["empty"] },
                new StubManifestLocalizer(),
                new StubHttpContextAccessor());

            var result = controller.Manifest("empty");

            var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value)
                .IsTypeOf<FurionSandboxPluginManifest>())!;
            await Assert.That(body.PluginId).IsEqualTo("empty");
            await Assert.That(body.Documents.Count).IsEqualTo(0);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// 验证超过大小上限的多语言文件被跳过
    /// </summary>
    [Test]
    public async Task Manifest_OversizedLocalizedFile_IsSkipped()
    {
        var root = Directory.CreateTempSubdirectory("furion-sandbox-manifest-large-").FullName;
        try
        {
            File.WriteAllText(Path.Combine(root, FurionDefaults.ManifestFileName), "{\"id\":\"large\"}");
            File.WriteAllText(Path.Combine(root, "furion-plugin.zh-CN.json"), new string('x', (512 * 1024) + 1));
            var manifest = new FurionPluginManifest { Id = "large", Name = "Large", Version = "1.0.0" };
            var controller = new PluginsController(
                new StubPluginAdministration { RunningRecords = [MakeRecord("large", manifest, root)], InstalledIds = ["large"] },
                new StubManifestLocalizer { AvailableCultures = ["zh-CN"] },
                new StubHttpContextAccessor());

            var result = controller.Manifest("large");

            var body = (await Assert.That((await Assert.That(result).IsTypeOf<OkObjectResult>())!.Value)
                .IsTypeOf<FurionSandboxPluginManifest>())!;
            await Assert.That(body.Documents.Count).IsEqualTo(1);
            await Assert.That(body.Documents[0].Culture).IsNull();
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }

    /// <summary>
    /// 验证未知插件标识返回 404
    /// </summary>
    [Test]
    public async Task Manifest_UnknownId_Returns404()
    {
        var controller = new PluginsController(new StubPluginAdministration { RunningRecords = [], InstalledIds = [] },
            new StubManifestLocalizer(), new StubHttpContextAccessor());

        var result = controller.Manifest("missing");

        await Assert.That(result).IsTypeOf<NotFoundResult>();
    }

    /// <summary>
    /// 构造测试用插件记录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="manifest">插件清单</param>
    /// <param name="installPath">安装目录</param>
    /// <returns>插件记录</returns>
    private static FurionPluginRecord MakeRecord(string pluginId, FurionPluginManifest manifest, string installPath) => new()
    {
        PluginId = pluginId,
        Manifest = manifest,
        State = FurionPluginState.Enabled,
        InstallPath = installPath,
        InstalledAtUtc = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero)
    };
}
