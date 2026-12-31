// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Feeds;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Sandbox.Controllers;
using Furion.Sandbox.Models;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.IO.Compression;
using System.Text;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 插件管理控制器的包源端点测试
/// </summary>
public sealed class FurionSandboxPluginsControllerSourcesTests
{
    /// <summary>
    /// 验证包源列表与搜索结果补齐安装状态
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SearchSources_ReturnsInstalledAndUpgradeState(CancellationToken cancellationToken)
    {
        var feed = new StubFeedAdministration();
        feed.SourceItems = [new FurionPluginFeedSource("s1", "Local", "local", "/tmp/feed", true)];
        feed.Packages =
        [
            new FurionPluginFeedPackage(
                "s1",
                "Local",
                "demo-plugin",
                "Demo",
                "desc",
                "author",
                "MIT",
                ["demo"],
                "1.1.0",
                [
                    new FurionPluginFeedVersion("1.1.0", null, null, 10, false),
                    new FurionPluginFeedVersion("1.0.0", null, null, 10, false)
                ],
                null,
                null)
        ];
        var controller = CreateController(new StubPluginAdministration { InstalledIds = ["demo-plugin"], RunningRecords = [MakeRecord("demo-plugin", "1.0.0")] }, feed);

        var list = await Assert.That(controller.ListSources()).IsTypeOf<OkObjectResult>();
        var sourceRows = (await Assert.That(list!.Value).IsTypeOf<FurionSandboxFeedSourceRow[]>())!;
        await Assert.That(sourceRows).HasSingleItem();

        var result = await controller.SearchSources(null, null, cancellationToken);
        var ok = (await Assert.That(result).IsTypeOf<OkObjectResult>())!;
        var rows = (await Assert.That(ok.Value).IsTypeOf<FurionSandboxFeedPackageRow[]>())!;
        var row = (await Assert.That(rows).HasSingleItem())!;
        await Assert.That(row.Installed).IsTrue();
        await Assert.That(row.InstalledVersion).IsEqualTo("1.0.0");
        await Assert.That(row.UpgradeAvailable).IsTrue();
    }

    /// <summary>
    /// 验证管理面缺失时源端点返回 503
    /// </summary>
    [Test]
    public async Task Sources_WithoutAdministration_Return503()
    {
        var controller = CreateController(new StubPluginAdministration { RunningRecords = [] }, null);

        await Assert.That(controller.ListSources()).IsTypeOf<StatusCodeResult>();
        await Assert.That(controller.RemoveSource("missing")).IsTypeOf<StatusCodeResult>();
        await Assert.That((await Assert.That(controller.ListSources()).IsTypeOf<StatusCodeResult>())!.StatusCode)
            .IsEqualTo(StatusCodes.Status503ServiceUnavailable);
    }

    /// <summary>
    /// 验证从源安装把包交给管理面
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InstallFromSource_SpoolsPackageAndInstalls(CancellationToken cancellationToken)
    {
        var feed = new StubFeedAdministration();
        feed.PackageBytes = CreatePackage();
        var record = MakeRecord("demo-plugin", "1.0.0");
        var administration = new StubPluginAdministration { RunningRecords = [], InstallResult = [record] };
        var controller = CreateController(administration, feed);

        var result = await controller.InstallFromSource(
            "s1",
            new FurionSandboxFeedPackageRequest("demo-plugin", "1.0.0"),
            approve: false,
            allowUnsigned: false,
            overrideReservedIdentity: false,
            confirmSystem: false,
            cancellationToken);

        var ok = (await Assert.That(result).IsTypeOf<OkObjectResult>())!;
        var body = (await Assert.That(ok.Value).IsTypeOf<FurionSandboxOperationResult>())!;
        await Assert.That(body.Plugins).Contains("demo-plugin");
        await Assert.That(feed.LastOpenedVersion).IsEqualTo("1.0.0");
    }

    /// <summary>
    /// 验证新增与移除源返回对应响应
    /// </summary>
    [Test]
    public async Task AddAndRemoveSource_ReturnExpectedResults()
    {
        var feed = new StubFeedAdministration();
        var controller = CreateController(new StubPluginAdministration { RunningRecords = [] }, feed);

        var added = controller.AddSource(new FurionSandboxFeedSourceRequest("Feed", "/tmp/feed", true));
        var ok = (await Assert.That(added).IsTypeOf<OkObjectResult>())!;
        var row = (await Assert.That(ok.Value).IsTypeOf<FurionSandboxFeedSourceRow>())!;
        await Assert.That(row.Name).IsEqualTo("Feed");

        var removed = controller.RemoveSource(row.Id);
        await Assert.That(removed).IsTypeOf<NoContentResult>();
        await Assert.That(feed.SourceItems).IsEmpty();
    }

    /// <summary>
    /// 验证源包行映射图标与清单元数据
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SearchSources_MapsIconAndMetadata(CancellationToken cancellationToken)
    {
        var feed = new StubFeedAdministration();
        feed.SourceItems = [new FurionPluginFeedSource("s1", "Local", "local", "/tmp/feed", true)];
        feed.Packages =
        [
            new FurionPluginFeedPackage(
                "s1",
                "Local",
                "demo-plugin",
                "Demo",
                "desc",
                "author",
                "MIT",
                ["demo"],
                "1.1.0",
                [new FurionPluginFeedVersion("1.1.0", null, null, 10, false, "6", true, "Alice")],
                "https://feed.test/icon.png",
                "https://example.com",
                "Acme",
                "https://example.com/repo",
                true)
        ];
        var controller = CreateController(new StubPluginAdministration { RunningRecords = [] }, feed);

        var result = await controller.SearchSources(null, null, cancellationToken);
        var ok = (await Assert.That(result).IsTypeOf<OkObjectResult>())!;
        var rows = (await Assert.That(ok.Value).IsTypeOf<FurionSandboxFeedPackageRow[]>())!;
        var row = rows.Single();
        await Assert.That(row.HasIcon).IsTrue();
        await Assert.That(row.Company).IsEqualTo("Acme");
        await Assert.That(row.Repository).IsEqualTo("https://example.com/repo");
        await Assert.That(row.Versions[0].TargetFurionVersion).IsEqualTo("6");
        await Assert.That(row.Versions[0].Signed).IsTrue();
        await Assert.That(row.Versions[0].Signer).IsEqualTo("Alice");
    }

    /// <summary>
    /// 验证图标读取返回文件与缺失结果
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task FeedPackageIcon_ReturnsFileOrNotFound(CancellationToken cancellationToken)
    {
        var feed = new StubFeedAdministration { Icon = new FurionPluginFeedIcon([1, 2, 3], "image/png") };
        var controller = CreateController(new StubPluginAdministration { RunningRecords = [] }, feed);

        var result = await controller.FeedPackageIcon("s1", "demo-plugin", "1.0.0", cancellationToken);
        var file = (await Assert.That(result).IsTypeOf<FileContentResult>())!;
        await Assert.That(file.ContentType).IsEqualTo("image/png");
        await Assert.That(file.FileContents.SequenceEqual(new byte[] { 1, 2, 3 })).IsTrue();

        feed.Icon = null;
        var missing = await controller.FeedPackageIcon("s1", "demo-plugin", "1.0.0", cancellationToken);
        await Assert.That(missing).IsTypeOf<NotFoundResult>();
    }

    /// <summary>
    /// 创建控制器
    /// </summary>
    /// <param name="administration">插件管理面</param>
    /// <param name="feed">包源管理面</param>
    /// <returns>控制器</returns>
    private static PluginsController CreateController(IFurionPluginAdministration administration, IFurionPluginFeedAdministration? feed) =>
        new(
            administration,
            new StubManifestLocalizer(),
            new StubHttpContextAccessor { HttpContext = new DefaultHttpContext() },
            new FurionOptions(),
            feedAdministration: feed);

    /// <summary>
    /// 创建测试插件包
    /// </summary>
    /// <returns>包字节</returns>
    private static byte[] CreatePackage()
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = zip.CreateEntry("furion-plugin.json");
            using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
            writer.Write("{\"id\":\"demo-plugin\",\"name\":\"Demo\",\"version\":\"1.0.0\",\"entry\":\"Demo.dll\"}");
        }

        return stream.ToArray();
    }

    /// <summary>
    /// 创建测试插件记录
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">版本号</param>
    /// <returns>插件记录</returns>
    private static FurionPluginRecord MakeRecord(string pluginId, string version) => new()
    {
        PluginId = pluginId,
        Manifest = new FurionPluginManifest { Id = pluginId, Name = pluginId, Version = version, Entry = "Demo.dll" },
        State = FurionPluginState.Enabled,
        InstallPath = "/tmp/" + pluginId,
        InstalledAtUtc = DateTimeOffset.UtcNow
    };

    /// <summary>
    /// 内存包源管理面替身
    /// </summary>
    private sealed class StubFeedAdministration : IFurionPluginFeedAdministration
    {
        /// <summary>
        /// 源列表
        /// </summary>
        public List<FurionPluginFeedSource> SourceItems { get; set; } = [];

        /// <summary>
        /// 搜索结果
        /// </summary>
        public IReadOnlyList<FurionPluginFeedPackage> Packages { get; set; } = [];

        /// <summary>
        /// 取出的包字节
        /// </summary>
        public byte[] PackageBytes { get; set; } = [];

        /// <summary>
        /// 最近打开请求的版本
        /// </summary>
        public string? LastOpenedVersion { get; private set; }

        /// <summary>
        /// 图标读取结果
        /// </summary>
        public FurionPluginFeedIcon? Icon { get; set; }

        /// <inheritdoc />
        public IReadOnlyList<FurionPluginFeedSource> Sources => SourceItems;

        /// <inheritdoc />
        public FurionPluginFeedSource AddSource(string name, string location, bool enabled = true)
        {
            var source = new FurionPluginFeedSource(Guid.NewGuid().ToString("N"), name, "local", location, enabled);
            SourceItems.Add(source);
            return source;
        }

        /// <inheritdoc />
        public FurionPluginFeedSource UpdateSource(string id, string name, string location, bool enabled)
        {
            var source = new FurionPluginFeedSource(id, name, "local", location, enabled);
            SourceItems = SourceItems.Select(item => item.Id == id ? source : item).ToList();
            return source;
        }

        /// <inheritdoc />
        public void RemoveSource(string id) => SourceItems.RemoveAll(item => item.Id == id);

        /// <inheritdoc />
        public Task<IReadOnlyList<FurionPluginFeedPackage>> SearchAsync(string? query, string? sourceId = null, bool includePrerelease = true, CancellationToken cancellationToken = default) =>
            Task.FromResult(Packages);

        /// <inheritdoc />
        public Task<Stream> OpenPackageAsync(string sourceId, string pluginId, string version, CancellationToken cancellationToken = default)
        {
            LastOpenedVersion = version;
            return Task.FromResult<Stream>(new MemoryStream(PackageBytes));
        }

        /// <inheritdoc />
        public Task<FurionPluginFeedIcon?> OpenIconAsync(string sourceId, string pluginId, string version, CancellationToken cancellationToken = default) =>
            Task.FromResult(Icon);
    }
}
