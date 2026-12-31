// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Feeds;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 插件包源管理与协议测试
/// </summary>
/// <remarks>
/// 覆盖本地文件夹源、HTTP 协议源与非法配置。
/// </remarks>
public sealed class FurionPluginFeedAdministrationTests
{
    /// <summary>
    /// 验证本地源扫描、搜索与打开包
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task LocalSource_ScanSearchAndOpenPackage(CancellationToken cancellationToken)
    {
        using var fixture = new FeedFixture();
        var folder = Path.Combine(fixture.Root, "local-feed");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "demo-1.0.0.fpkg"), CreatePackage("demo-plugin", "1.0.0", "Demo Plugin"));
        File.WriteAllBytes(Path.Combine(folder, "demo-1.1.0.fpkg"), CreatePackage("demo-plugin", "1.1.0", "Demo Plugin"));
        File.WriteAllBytes(Path.Combine(folder, "other.fpkg"), CreatePackage("other-plugin", "2.0.0", "Other Plugin"));

        var source = fixture.Administration.AddSource("Local", folder);
        await Assert.That(source.Kind).IsEqualTo("local");
        await Assert.That(fixture.Administration.Sources).HasSingleItem();

        var packages = await fixture.Administration.SearchAsync("demo", cancellationToken: cancellationToken);
        var demo = (await Assert.That(packages).HasSingleItem())!;
        await Assert.That(demo.PluginId).IsEqualTo("demo-plugin");
        await Assert.That(demo.LatestVersion).IsEqualTo("1.1.0");
        await Assert.That(demo.Versions.Count).IsEqualTo(2);
        await Assert.That(demo.Versions[0].Version).IsEqualTo("1.1.0");

        await using var stream = await fixture.Administration.OpenPackageAsync(source.Id, "demo-plugin", "1.1.0", cancellationToken);
        var manifest = FurionPluginPackageReader.ReadManifest(stream);
        await Assert.That(manifest.Version).IsEqualTo("1.1.0");
    }

    /// <summary>
    /// 验证本地源缺少版本时报包不存在
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task LocalSource_MissingVersion_RejectsWithCode(CancellationToken cancellationToken)
    {
        using var fixture = new FeedFixture();
        var folder = Path.Combine(fixture.Root, "local-feed");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "demo.fpkg"), CreatePackage("demo-plugin", "1.0.0", "Demo Plugin"));
        var source = fixture.Administration.AddSource("Local", folder);

        var error = await Assert.That(async () => await fixture.Administration.OpenPackageAsync(source.Id, "demo-plugin", "9.9.9", cancellationToken))
            .ThrowsExactly<FurionPluginFeedException>();
        await Assert.That(error!.Code).IsEqualTo(FurionDefaults.PluginFeedPackageNotFoundCode);
    }

    /// <summary>
    /// 验证 HTTP 源搜索并校验下载内容
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HttpSource_SearchAndDownload_ValidatesPackage(CancellationToken cancellationToken)
    {
        using var fixture = new FeedFixture();
        var bytes = CreatePackage("remote-plugin", "1.0.0", "Remote Plugin");
        var digest = Convert.ToHexString(SHA256.HashData(bytes));
        fixture.Handler = request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/index.json", StringComparison.Ordinal))
            {
                return Json(HttpStatusCode.OK, """
                    {
                      "version": 1,
                      "name": "Test Feed",
                      "resources": [
                        { "@type": "Furion.PluginFeed.Search/1.0.0", "@id": "search" },
                        { "@type": "Furion.PluginFeed.Package/1.0.0", "@id": "packages/{id}/{version}" },
                        { "@type": "Furion.PluginFeed.Download/1.0.0", "@id": "packages/{id}/{version}/download" }
                      ]
                    }
                    """);
            }

            if (path.EndsWith("/search", StringComparison.Ordinal))
            {
                var item = JsonSerializer.Serialize(new
                {
                    id = "remote-plugin",
                    name = "Remote Plugin",
                    description = "Remote package",
                    author = "Alice",
                    license = "MIT",
                    tags = new[] { "demo" },
                    latestVersion = "1.0.0",
                    versions = new[]
                    {
                        new { version = "1.0.0", publishedAtUtc = DateTimeOffset.Parse("2026-01-01T00:00:00Z"), sha256 = digest, sizeBytes = bytes.Length, yanked = false }
                    }
                });
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($"{{\"items\":[{item}],\"total\":1}}", Encoding.UTF8, "application/json")
                };
            }

            if (path.EndsWith("/download", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
            }

            if (path.EndsWith("/1.0.0", StringComparison.Ordinal))
            {
                var item = JsonSerializer.Serialize(new
                {
                    id = "remote-plugin",
                    name = "Remote Plugin",
                    tags = Array.Empty<string>(),
                    latestVersion = "1.0.0",
                    versions = new[]
                    {
                        new { version = "1.0.0", publishedAtUtc = DateTimeOffset.Parse("2026-01-01T00:00:00Z"), sha256 = digest, sizeBytes = bytes.Length, yanked = false }
                    }
                });
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent(item, Encoding.UTF8, "application/json")
                };
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        };

        var source = fixture.Administration.AddSource("Remote", "https://feed.test/v3/index.json");
        await Assert.That(source.Kind).IsEqualTo("http");
        var packages = await fixture.Administration.SearchAsync(null, source.Id, cancellationToken: cancellationToken);
        var package = (await Assert.That(packages).HasSingleItem())!;
        await Assert.That(package.PluginId).IsEqualTo("remote-plugin");
        await Assert.That(package.SourceId).IsEqualTo(source.Id);
        await Assert.That(package.Versions[0].Sha256).IsEqualTo(digest);

        await using var stream = await fixture.Administration.OpenPackageAsync(source.Id, "remote-plugin", "1.0.0", cancellationToken);
        var manifest = FurionPluginPackageReader.ReadManifest(stream);
        await Assert.That(manifest.Id).IsEqualTo("remote-plugin");
    }

    /// <summary>
    /// 验证摘要不符时拒绝下载结果
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HttpSource_DigestMismatch_RejectsPackage(CancellationToken cancellationToken)
    {
        using var fixture = new FeedFixture();
        var bytes = CreatePackage("remote-plugin", "1.0.0", "Remote Plugin");
        fixture.Handler = request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/index.json", StringComparison.Ordinal))
            {
                return Json(HttpStatusCode.OK, """
                    {
                      "version": 1,
                      "resources": [
                        { "@type": "Furion.PluginFeed.Search/1.0.0", "@id": "search" },
                        { "@type": "Furion.PluginFeed.Package/1.0.0", "@id": "packages/{id}/{version}" },
                        { "@type": "Furion.PluginFeed.Download/1.0.0", "@id": "packages/{id}/{version}/download" }
                      ]
                    }
                    """);
            }

            if (path.EndsWith("/download", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(bytes) };
            }

            var item = JsonSerializer.Serialize(new
            {
                id = "remote-plugin",
                name = "Remote Plugin",
                tags = Array.Empty<string>(),
                latestVersion = "1.0.0",
                versions = new[]
                {
                    new { version = "1.0.0", sha256 = new string('0', 64), sizeBytes = bytes.Length, yanked = false }
                }
            });
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(item, Encoding.UTF8, "application/json")
            };
        };
        var source = fixture.Administration.AddSource("Remote", "https://feed.test/index.json");

        var error = await Assert.That(async () => await fixture.Administration.OpenPackageAsync(source.Id, "remote-plugin", "1.0.0", cancellationToken))
            .ThrowsExactly<FurionPluginFeedException>();
        await Assert.That(error!.Code).IsEqualTo(FurionDefaults.PluginFeedPackageInvalidCode);
    }

    /// <summary>
    /// 验证非法源配置被拒绝
    /// </summary>
    [Test]
    public async Task AddSource_InvalidInput_Rejects()
    {
        using var fixture = new FeedFixture();
        await Assert.That(() => fixture.Administration.AddSource(" ", fixture.Root)).ThrowsExactly<FurionPluginFeedException>();
        await Assert.That(() => fixture.Administration.AddSource("Bad", "ftp://feed.test/index.json")).ThrowsExactly<FurionPluginFeedException>();
        await Assert.That(() => fixture.Administration.AddSource("Missing", Path.Combine(fixture.Root, "missing"))).ThrowsExactly<FurionPluginFeedException>();

        var folder = Path.Combine(fixture.Root, "feed");
        Directory.CreateDirectory(folder);
        _ = fixture.Administration.AddSource("Local", folder);
        await Assert.That(() => fixture.Administration.AddSource("Duplicate", folder)).ThrowsExactly<FurionPluginFeedException>();
        await Assert.That(() => fixture.Administration.RemoveSource("missing")).ThrowsExactly<FurionPluginFeedException>();
    }

    /// <summary>
    /// 验证本地源暴露图标与清单元数据
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task LocalSource_ExposesIconAndManifestMetadata(CancellationToken cancellationToken)
    {
        using var fixture = new FeedFixture();
        var folder = Path.Combine(fixture.Root, "local-feed");
        Directory.CreateDirectory(folder);
        var manifest = JsonSerializer.Serialize(new
        {
            id = "icon-plugin",
            name = "Icon Plugin",
            version = "1.0.0",
            entry = "Demo.dll",
            icon = "assets/icon.svg",
            company = "Acme",
            repository = "https://example.com/repo",
            targetFurionVersion = "6",
            tags = new[] { "demo" }
        });
        using var package = TestHelpers.Package(
            (FurionDefaults.ManifestFileName, manifest),
            ("Demo.dll", "fake"),
            ("assets/icon.svg", "<svg xmlns=\"http://www.w3.org/2000/svg\"></svg>"));
        File.WriteAllBytes(Path.Combine(folder, "icon-plugin.fpkg"), package.ToArray());
        File.WriteAllBytes(Path.Combine(folder, "plain-plugin.fpkg"), CreatePackage("plain-plugin", "1.0.0", "Plain Plugin"));

        var source = fixture.Administration.AddSource("Local", folder);
        var packages = await fixture.Administration.SearchAsync(null, source.Id, cancellationToken: cancellationToken);
        var iconPackage = packages.First(package => package.PluginId == "icon-plugin");
        await Assert.That(iconPackage.HasIcon).IsTrue();
        await Assert.That(iconPackage.Company).IsEqualTo("Acme");
        await Assert.That(iconPackage.Repository).IsEqualTo("https://example.com/repo");
        await Assert.That(iconPackage.Versions[0].TargetFurionVersion).IsEqualTo("6");

        var icon = await fixture.Administration.OpenIconAsync(source.Id, "icon-plugin", "1.0.0", cancellationToken);
        await Assert.That(icon).IsNotNull();
        await Assert.That(icon!.ContentType).IsEqualTo("image/svg+xml");
        await Assert.That(Encoding.UTF8.GetString(icon.Content)).Contains("http://www.w3.org/2000/svg");

        var plain = await fixture.Administration.SearchAsync("plain", source.Id, cancellationToken: cancellationToken);
        var plainPackage = plain.Single();
        await Assert.That(plainPackage.HasIcon).IsFalse();
        var missing = await fixture.Administration.OpenIconAsync(source.Id, "plain-plugin", "1.0.0", cancellationToken);
        await Assert.That(missing).IsNull();
    }

    /// <summary>
    /// 验证 HTTP 源暴露图标与版本元数据
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task HttpSource_ExposesIconAndVersionMetadata(CancellationToken cancellationToken)
    {
        using var fixture = new FeedFixture();
        var iconBytes = new byte[] { 1, 2, 3, 4 };
        fixture.Handler = request =>
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/index.json", StringComparison.Ordinal))
            {
                return Json(HttpStatusCode.OK, """
                    {
                      "version": 1,
                      "resources": [
                        { "@type": "Furion.PluginFeed.Search/1.0.0", "@id": "search" },
                        { "@type": "Furion.PluginFeed.Package/1.0.0", "@id": "packages/{id}/{version}" },
                        { "@type": "Furion.PluginFeed.Download/1.0.0", "@id": "packages/{id}/{version}/download" }
                      ]
                    }
                    """);
            }

            if (path.EndsWith("/icon.png", StringComparison.Ordinal))
            {
                var content = new ByteArrayContent(iconBytes);
                content.Headers.ContentType = new MediaTypeHeaderValue("image/png");
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = content };
            }

            var item = JsonSerializer.Serialize(new
            {
                id = "remote-plugin",
                name = "Remote Plugin",
                company = "Acme",
                repository = "https://example.com/repo",
                tags = new[] { "demo" },
                iconUrl = "icon.png",
                latestVersion = "1.0.0",
                versions = new[]
                {
                    new
                    {
                        version = "1.0.0",
                        sha256 = new string('a', 64),
                        sizeBytes = 16,
                        yanked = false,
                        targetFurionVersion = "6",
                        signed = true,
                        signer = "Alice <alice@example.com>"
                    }
                }
            });
            if (path.EndsWith("/search", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = new StringContent($"{{\"items\":[{item}],\"total\":1}}", Encoding.UTF8, "application/json")
                };
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(item, Encoding.UTF8, "application/json")
            };
        };

        var source = fixture.Administration.AddSource("Remote", "https://feed.test/index.json");
        var packages = await fixture.Administration.SearchAsync(null, source.Id, cancellationToken: cancellationToken);
        var package = packages.Single();
        await Assert.That(package.HasIcon).IsTrue();
        await Assert.That(package.IconUrl).IsEqualTo("https://feed.test/icon.png");
        await Assert.That(package.Company).IsEqualTo("Acme");
        await Assert.That(package.Repository).IsEqualTo("https://example.com/repo");
        await Assert.That(package.Versions[0].TargetFurionVersion).IsEqualTo("6");
        await Assert.That(package.Versions[0].Signed).IsTrue();
        await Assert.That(package.Versions[0].Signer).IsEqualTo("Alice <alice@example.com>");

        var icon = await fixture.Administration.OpenIconAsync(source.Id, "remote-plugin", "1.0.0", cancellationToken);
        await Assert.That(icon).IsNotNull();
        await Assert.That(icon!.ContentType).IsEqualTo("image/png");
        await Assert.That(icon.Content.SequenceEqual(iconBytes)).IsTrue();
    }

    /// <summary>
    /// 验证单个源失败不阻断其余源搜索
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task SearchAsync_BrokenHttpSource_KeepsLocalResults(CancellationToken cancellationToken)
    {
        using var fixture = new FeedFixture();
        var folder = Path.Combine(fixture.Root, "local-feed");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "demo.fpkg"), CreatePackage("demo-plugin", "1.0.0", "Demo Plugin"));
        _ = fixture.Administration.AddSource("Local", folder);
        fixture.Handler = static _ => throw new InvalidOperationException("broken feed handler");
        _ = fixture.Administration.AddSource("Broken", "https://broken.test/index.json");

        var packages = await fixture.Administration.SearchAsync(null, cancellationToken: cancellationToken);

        var package = (await Assert.That(packages).HasSingleItem())!;
        await Assert.That(package.PluginId).IsEqualTo("demo-plugin");
    }

    /// <summary>
    /// 验证协议字段非法时按协议错误拒绝
    /// </summary>
    [Test]
    public async Task ProtocolInvalidFields_RejectWithProtocolError()
    {
        var source = new FurionPluginFeedSource("feed-1", "Feed", "http", "https://feed.test/index.json", true);
        var badDigest = """
            {"items":[{"id":"remote-plugin","name":"Remote","latestVersion":"1.0.0","versions":[{"version":"1.0.0","sha256":"abc","sizeBytes":1,"yanked":false}]}]}
            """;
        var badDigestError = await Assert.That(() => FurionPluginFeedProtocol.ParseSearch(Encoding.UTF8.GetBytes(badDigest), source, new Uri("https://feed.test/index.json")))
            .ThrowsExactly<FurionPluginFeedException>();
        await Assert.That(badDigestError!.Code).IsEqualTo(FurionDefaults.PluginFeedProtocolInvalidCode);

        var badLatest = """
            {"items":[{"id":"remote-plugin","name":"Remote","latestVersion":"2.0.0","versions":[{"version":"1.0.0","sizeBytes":1,"yanked":false}]}]}
            """;
        var badLatestError = await Assert.That(() => FurionPluginFeedProtocol.ParseSearch(Encoding.UTF8.GetBytes(badLatest), source, new Uri("https://feed.test/index.json")))
            .ThrowsExactly<FurionPluginFeedException>();
        await Assert.That(badLatestError!.Code).IsEqualTo(FurionDefaults.PluginFeedProtocolInvalidCode);

        var negativeSize = """
            {"items":[{"id":"remote-plugin","name":"Remote","latestVersion":"1.0.0","versions":[{"version":"1.0.0","sizeBytes":-1,"yanked":false}]}]}
            """;
        var negativeSizeError = await Assert.That(() => FurionPluginFeedProtocol.ParseSearch(Encoding.UTF8.GetBytes(negativeSize), source, new Uri("https://feed.test/index.json")))
            .ThrowsExactly<FurionPluginFeedException>();
        await Assert.That(negativeSizeError!.Code).IsEqualTo(FurionDefaults.PluginFeedProtocolInvalidCode);
    }

    /// <summary>
    /// 验证搜索地址保留已有查询参数且不把查询参数拼到片段之后
    /// </summary>
    [Test]
    public async Task BuildSearchUri_KeepsExistingQueryAndDropsFragment()
    {
        var uri = FurionPluginFeedProtocol.BuildSearchUri(
            new Uri("https://feed.test/search?channel=beta#section"),
            "hello world",
            includePrerelease: false);

        await Assert.That(uri.AbsoluteUri).DoesNotContain("#");
        await Assert.That(uri.AbsoluteUri).Contains("?channel=beta&q=hello%20world&skip=0&take=500&includePrerelease=false");
    }

    /// <summary>
    /// 验证本地源展示信息取最新版本的清单
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task LocalSource_UsesLatestManifestMetadata(CancellationToken cancellationToken)
    {
        using var fixture = new FeedFixture();
        var folder = Path.Combine(fixture.Root, "local-feed");
        Directory.CreateDirectory(folder);
        File.WriteAllBytes(Path.Combine(folder, "demo-1.0.0.fpkg"), CreatePackage("demo-plugin", "1.0.0", "Old Name", "old description", "Old Co"));
        File.WriteAllBytes(Path.Combine(folder, "demo-1.1.0.fpkg"), CreatePackage("demo-plugin", "1.1.0", "New Name", "new description", "New Co"));
        var source = fixture.Administration.AddSource("Local", folder);

        var packages = await fixture.Administration.SearchAsync("demo", source.Id, cancellationToken: cancellationToken);

        var package = (await Assert.That(packages).HasSingleItem())!;
        await Assert.That(package.LatestVersion).IsEqualTo("1.1.0");
        await Assert.That(package.Name).IsEqualTo("New Name");
        await Assert.That(package.Description).IsEqualTo("new description");
        await Assert.That(package.Company).IsEqualTo("New Co");
    }

    /// <summary>
    /// 创建测试插件包字节
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">版本号</param>
    /// <param name="name">展示名称</param>
    /// <param name="description">功能描述，默认空</param>
    /// <param name="company">所属公司，默认空</param>
    /// <returns>包字节</returns>
    private static byte[] CreatePackage(string pluginId, string version, string name, string? description = null, string? company = null)
    {
        var manifest = JsonSerializer.Serialize(new
        {
            id = pluginId,
            name,
            version,
            description,
            company,
            entry = "Demo.dll"
        });
        using var package = TestHelpers.Package(
            (FurionDefaults.ManifestFileName, manifest),
            ("Demo.dll", "fake"));
        return package.ToArray();
    }

    /// <summary>
    /// 创建 JSON 响应
    /// </summary>
    /// <param name="status">状态码</param>
    /// <param name="json">JSON 文本</param>
    /// <returns>HTTP 响应</returns>
    private static HttpResponseMessage Json(HttpStatusCode status, string json) =>
        new(status) { Content = new StringContent(json, Encoding.UTF8, "application/json") };

    /// <summary>
    /// 测试夹具
    /// </summary>
    private sealed class FeedFixture : IDisposable
    {
        /// <summary>
        /// 临时内容根
        /// </summary>
        internal string Root { get; } = Directory.CreateTempSubdirectory("furion-feed-").FullName;

        /// <summary>
        /// 待测管理面
        /// </summary>
        internal FurionPluginFeedAdministration Administration { get; }

        /// <summary>
        /// 请求处理器
        /// </summary>
        internal Func<HttpRequestMessage, HttpResponseMessage> Handler
        {
            get => _handler;
            set => _handler = value;
        }

        /// <summary>
        /// 当前请求处理器
        /// </summary>
        private Func<HttpRequestMessage, HttpResponseMessage> _handler =
            static _ => new HttpResponseMessage(HttpStatusCode.NotFound);

        /// <summary>
        /// 初始化夹具
        /// </summary>
        internal FeedFixture()
        {
            Administration = new FurionPluginFeedAdministration(
                new FurionOptions(),
                new TestHelpers.FakeEnvironment(Root),
                new StubHttpClientFactory(() => new HttpClient(new CallbackHandler(request => _handler(request)), disposeHandler: true)),
                NullLogger<FurionPluginFeedAdministration>.Instance);
        }

        /// <inheritdoc />
        public void Dispose() => TestHelpers.TryDeleteDirectory(Root);
    }

    /// <summary>
    /// 回调式 HTTP 处理器
    /// </summary>
    /// <param name="callback">请求回调</param>
    private sealed class CallbackHandler(Func<HttpRequestMessage, HttpResponseMessage> callback) : HttpMessageHandler
    {
        /// <inheritdoc />
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(callback(request));
    }

    /// <summary>
    /// 固定客户端的 HTTP 客户端工厂
    /// </summary>
    /// <param name="factory">客户端工厂</param>
    private sealed class StubHttpClientFactory(Func<HttpClient> factory) : IHttpClientFactory
    {
        /// <inheritdoc />
        public HttpClient CreateClient(string name) => factory();
    }
}
