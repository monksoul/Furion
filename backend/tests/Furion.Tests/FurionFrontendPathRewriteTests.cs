// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Registry.Events;
using Furion.Web.Frontend;
using Microsoft.Extensions.Primitives;
using System.Text;

namespace Furion.Tests;

/// <summary>
/// 前端根路径改写测试
/// </summary>
/// <remarks>
/// 覆盖 HTML 属性、样式与 CSS 的根绝对地址改写。
/// 覆盖挂载前缀、基路径、请求基址与缓存驱逐。
/// </remarks>
public sealed class FurionFrontendPathRewriteTests
{
    /// <summary>
    /// 验证 HTML 中声明的根绝对地址补上挂载前缀
    /// </summary>
    [Test]
    public async Task RewriteHtml_MatchingRootAttributes_AreRewritten()
    {
        const string html = """
            <!DOCTYPE html><html><head><base href="/"><link rel="stylesheet" href="/guide/site.css"><script src="/guide/app.js"></script></head><body style="background:url('/guide/bg.png')"><a href="/guide/guide?x=1#top">guide</a><img srcset="/guide/a.png 1x, /guide/b.png 2x"><form action='/guide/submit'></form><style>.hero{background:url(/guide/hero.png)}</style></body></html>
            """;

        var result = FurionFrontendPathRewriter.RewriteHtml(html, "/furion/demo/ui", "/furion", ["/guide/"]);

        await Assert.That(result).Contains("<base href=\"/\">");
        await Assert.That(result).Contains("href=\"/furion/demo/ui/guide/site.css\"");
        await Assert.That(result).Contains("src=\"/furion/demo/ui/guide/app.js\"");
        await Assert.That(result).Contains("style=\"background:url('/furion/demo/ui/guide/bg.png')\"");
        await Assert.That(result).Contains("href=\"/furion/demo/ui/guide/guide?x=1#top\"");
        await Assert.That(result).Contains("srcset=\"/furion/demo/ui/guide/a.png 1x, /furion/demo/ui/guide/b.png 2x\"");
        await Assert.That(result).Contains("action='/furion/demo/ui/guide/submit'");
        await Assert.That(result).Contains(".hero{background:url(/furion/demo/ui/guide/hero.png)}");
    }

    /// <summary>
    /// 验证不匹配或已带前缀的地址保持原样
    /// </summary>
    [Test]
    public async Task RewriteHtml_UnmatchedValues_ArePreserved()
    {
        const string html = """
            <a href="docs/guide">relative</a><a href="//cdn.example.com/guide/x">cdn</a><a href="https://example.com/guide/x">external</a><a href="/other/x">other</a><a href="/furion/demo/ui/guide/x">prefixed</a><a href="/guide/x">matched</a>
            """;

        var result = FurionFrontendPathRewriter.RewriteHtml(html, "/furion/demo/ui", "/furion", ["/guide/"]);

        await Assert.That(result).Contains("href=\"docs/guide\"");
        await Assert.That(result).Contains("href=\"//cdn.example.com/guide/x\"");
        await Assert.That(result).Contains("href=\"https://example.com/guide/x\"");
        await Assert.That(result).Contains("href=\"/other/x\"");
        await Assert.That(result).Contains("href=\"/furion/demo/ui/guide/x\"");
        await Assert.That(result).DoesNotContain("/furion/demo/ui/furion");
    }

    /// <summary>
    /// 验证根通配声明不改写平台前缀与已有挂载前缀
    /// </summary>
    [Test]
    public async Task RewriteHtml_CatchAll_SkipsPlatformAndTargetPaths()
    {
        const string html = """
            <a href="/guide/x">docs</a><a href="/furion/admin">admin</a><a href="/furion/demo/y">target</a><a href="//cdn/x">cdn</a>
            """;

        var result = FurionFrontendPathRewriter.RewriteHtml(html, "/furion/demo", "/furion", ["/"]);

        await Assert.That(result).Contains("href=\"/furion/demo/guide/x\"");
        await Assert.That(result).Contains("href=\"/furion/admin\"");
        await Assert.That(result).Contains("href=\"/furion/demo/y\"");
        await Assert.That(result).Contains("href=\"//cdn/x\"");
    }

    /// <summary>
    /// 验证文本、注释与脚本内容不参与改写
    /// </summary>
    [Test]
    public async Task RewriteHtml_TextCommentsAndScripts_AreNotRewritten()
    {
        const string html = """
            <!-- <a href="/guide/comment">c</a> --><p>href="/guide/text"</p><script>const link = "/guide/script"; const tag = '<a href="/guide/tag">';</script><textarea><a href="/guide/area"></a></textarea><a href="/guide/ok">ok</a>
            """;

        var result = FurionFrontendPathRewriter.RewriteHtml(html, "/furion/demo", "/furion", ["/guide/"]);

        await Assert.That(result).Contains("<!-- <a href=\"/guide/comment\">c</a> -->");
        await Assert.That(result).Contains("<p>href=\"/guide/text\"</p>");
        await Assert.That(result).Contains("const link = \"/guide/script\";");
        await Assert.That(result).Contains("const tag = '<a href=\"/guide/tag\">';");
        await Assert.That(result).Contains("<textarea><a href=\"/guide/area\"></a></textarea>");
        await Assert.That(result).Contains("href=\"/furion/demo/guide/ok\"");
    }

    /// <summary>
    /// 验证多前缀与大小写不区分匹配按路径边界生效
    /// </summary>
    [Test]
    public async Task RewriteHtml_MultiplePrefixes_MatchByPathBoundary()
    {
        const string html = """
            <a href="/_NEXT/static/a.js">next</a><a href="/guide">docs</a><a href="/document">other</a>
            """;

        var result = FurionFrontendPathRewriter.RewriteHtml(html, "/furion/demo", "/furion", ["/_next/", "/guide"]);

        await Assert.That(result).Contains("href=\"/furion/demo/_NEXT/static/a.js\"");
        await Assert.That(result).Contains("href=\"/furion/demo/guide\"");
        await Assert.That(result).Contains("href=\"/document\"");
    }

    /// <summary>
    /// 验证 CSS 的 url 与 import 根绝对地址被改写
    /// </summary>
    [Test]
    public async Task RewriteCss_UrlsAndImports_AreRewritten()
    {
        const string css = """
            /* url(/guide/comment.png) */ @import "/guide/base.css"; @import url('/guide/theme.css'); .a { background: url(/guide/bg.png?x=1); } .b { background: url( "/guide/bg2.png" ) no-repeat; } .c { content: "url(/guide/text.png)"; }
            """;

        var result = FurionFrontendPathRewriter.RewriteCss(css, "/furion/demo", "/furion", ["/guide/"]);

        await Assert.That(result).Contains("/* url(/guide/comment.png) */");
        await Assert.That(result).Contains("@import \"/furion/demo/guide/base.css\";");
        await Assert.That(result).Contains("@import url('/furion/demo/guide/theme.css');");
        await Assert.That(result).Contains("url(/furion/demo/guide/bg.png?x=1)");
        await Assert.That(result).Contains("url( \"/furion/demo/guide/bg2.png\" )");
        await Assert.That(result).Contains("content: \"url(/guide/text.png)\"");
    }

    /// <summary>
    /// 验证 CSS 中不匹配的地址保持原样
    /// </summary>
    [Test]
    public async Task RewriteCss_UnmatchedValues_ArePreserved()
    {
        const string css = """
            .a { background: url(./bg.png); } .b { background: url(//cdn/bg.png); } .c { background: url(data:image/png;base64,AAAA); } .d { background: url(/other/bg.png); } .e { background: url(/furion/demo/guide/bg.png); }
            """;

        var result = FurionFrontendPathRewriter.RewriteCss(css, "/furion/demo", "/furion", ["/guide/"]);

        await Assert.That(result).IsEqualTo(css);
    }

    /// <summary>
    /// 验证普通插件槽按基路径、请求基址与自定义前缀改写 HTML 与 CSS
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Provider_PluginSlot_RewritesHtmlAndCssWithBasePathAndPathBase(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var files = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["/demo/index.html"] = "<html><head><title>demo</title></head><body><script src=\"/_next/static/app.js\"></script><a href=\"/guide/guide\">guide</a></body></html>",
            ["/demo/assets/app.css"] = ".hero { background: url(/assets/bg.png); }"
        };
        var raw = new MemoryFileProvider(files);
        var registry = new TestHelpers.FakeRouteRegistry();
        registry.Records.Add(CreateRecord(FurionPluginMountSlot.Plugin, "ui", ["/_next/", "/guide/", "/assets/"]));
        var options = new FurionOptions { RoutePrefix = "/studio" };
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        accessor.HttpContext.Request.PathBase = "/market";
        var html = new FurionPluginHtmlBaseFileProvider(raw, registry, options, accessor);
        var provider = new FurionFrontendAssetRewriteFileProvider(html, registry, options, accessor);

        var entry = Read(provider.GetFileInfo("/demo/index.html"));
        var css = Read(provider.GetFileInfo("/demo/assets/app.css"));

        await Assert.That(entry).Contains("<base href=\"/market/studio/demo/ui/\">");
        await Assert.That(entry).Contains("src=\"/market/studio/demo/ui/_next/static/app.js\"");
        await Assert.That(entry).Contains("href=\"/market/studio/demo/ui/guide/guide\"");
        await Assert.That(css).Contains("url(/market/studio/demo/ui/assets/bg.png)");
        await Assert.That(provider.CachedEntryCount).IsEqualTo(2);

        _ = Read(provider.GetFileInfo("/demo/index.html"));
        _ = Read(provider.GetFileInfo("/demo/assets/app.css"));

        await Assert.That(raw.ReadCount("/demo/index.html")).IsEqualTo(1);
        await Assert.That(raw.ReadCount("/demo/assets/app.css")).IsEqualTo(1);
    }

    /// <summary>
    /// 验证显式基址的 HTML 仍会改写根绝对地址
    /// </summary>
    [Test]
    public async Task Provider_ExplicitBaseHtml_StillGetsRewrite()
    {
        var raw = new MemoryFileProvider(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["/demo/index.html"] = "<html><head><base href=\"/custom/\"><title>demo</title></head><body><a href=\"/guide/x\">x</a></body></html>"
        });
        var registry = new TestHelpers.FakeRouteRegistry();
        registry.Records.Add(CreateRecord(FurionPluginMountSlot.Plugin, "app", ["/guide/"]));
        var options = new FurionOptions();
        var accessor = new HttpContextAccessor();
        var html = new FurionPluginHtmlBaseFileProvider(raw, registry, options, accessor);
        var provider = new FurionFrontendAssetRewriteFileProvider(html, registry, options, accessor);

        var result = Read(provider.GetFileInfo("/demo/index.html"));

        await Assert.That(result).Contains("<base href=\"/custom/\">");
        await Assert.That(result).Contains("href=\"/furion/demo/app/guide/x\"");
    }

    /// <summary>
    /// 验证根槽带请求基址时根绝对地址补请求基址
    /// </summary>
    [Test]
    public async Task Provider_RootSlotWithPathBase_RewritesRootPaths()
    {
        var raw = new MemoryFileProvider(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["/index.html"] = "<html><head><title>root</title></head><body><a href=\"/guide/x\">x</a></body></html>"
        });
        var registry = new TestHelpers.FakeRouteRegistry { RootMount = CreateRootRecord(["/guide/"]) };
        var options = new FurionOptions();
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        accessor.HttpContext.Request.PathBase = "/market";
        var html = new FurionPluginHtmlBaseFileProvider(raw, registry, options, accessor, slot: FurionPluginMountSlot.Root);
        var provider = new FurionFrontendAssetRewriteFileProvider(html, registry, options, accessor, slot: FurionPluginMountSlot.Root);

        var result = Read(provider.GetFileInfo("/index.html"));

        await Assert.That(result).Contains("<base href=\"/market/\">");
        await Assert.That(result).Contains("<meta name=\"furion-route-prefix\" content=\"/market/furion\">");
        await Assert.That(result).Contains("href=\"/market/guide/x\"");
    }

    /// <summary>
    /// 验证根槽没有请求基址时根绝对地址保持原样
    /// </summary>
    [Test]
    public async Task Provider_RootSlotWithoutPathBase_LeavesContentUnchanged()
    {
        var raw = new MemoryFileProvider(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["/index.html"] = "<html><head><title>root</title></head><body><a href=\"/guide/x\">x</a></body></html>"
        });
        var registry = new TestHelpers.FakeRouteRegistry { RootMount = CreateRootRecord(["/guide/"]) };
        var options = new FurionOptions();
        var accessor = new HttpContextAccessor();
        var html = new FurionPluginHtmlBaseFileProvider(raw, registry, options, accessor, slot: FurionPluginMountSlot.Root);
        var provider = new FurionFrontendAssetRewriteFileProvider(html, registry, options, accessor, slot: FurionPluginMountSlot.Root);

        var result = Read(provider.GetFileInfo("/index.html"));

        await Assert.That(result).Contains("<base href=\"/\">");
        await Assert.That(result).Contains("href=\"/guide/x\"");
        await Assert.That(provider.CachedEntryCount).IsEqualTo(0);
    }

    /// <summary>
    /// 验证未声明改写路径的前端内容保持原样
    /// </summary>
    [Test]
    public async Task Provider_WithoutRewritePaths_LeavesContentUnchanged()
    {
        var raw = new MemoryFileProvider(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["/demo/index.html"] = "<html><head><title>demo</title></head><body><a href=\"/guide/x\">x</a></body></html>"
        });
        var registry = new TestHelpers.FakeRouteRegistry();
        registry.Records.Add(CreateRecord(FurionPluginMountSlot.Plugin, "app", []));
        var options = new FurionOptions();
        var accessor = new HttpContextAccessor();
        var html = new FurionPluginHtmlBaseFileProvider(raw, registry, options, accessor);
        var provider = new FurionFrontendAssetRewriteFileProvider(html, registry, options, accessor);

        var result = Read(provider.GetFileInfo("/demo/index.html"));

        await Assert.That(result).Contains("<base href=\"/furion/demo/app/\">");
        await Assert.That(result).Contains("href=\"/guide/x\"");
        await Assert.That(provider.CachedEntryCount).IsEqualTo(0);
    }

    /// <summary>
    /// 验证插件卸载事件驱逐改写缓存
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Provider_Unload_EvictsCachedRewrite(CancellationToken cancellationToken)
    {
        var raw = new MemoryFileProvider(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["/demo/index.html"] = "<html><head><title>demo</title></head><body><a href=\"/guide/x\">x</a></body></html>"
        });
        var registry = new TestHelpers.FakeRouteRegistry();
        registry.Records.Add(CreateRecord(FurionPluginMountSlot.Plugin, "app", ["/guide/"]));
        var options = new FurionOptions();
        var accessor = new HttpContextAccessor();
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var html = new FurionPluginHtmlBaseFileProvider(raw, registry, options, accessor, bus);
        var provider = new FurionFrontendAssetRewriteFileProvider(html, registry, options, accessor, bus);

        _ = Read(provider.GetFileInfo("/demo/index.html"));
        await Assert.That(provider.CachedEntryCount).IsEqualTo(1);

        await bus.PublishAsync(new FurionPluginUninstalledEvent("demo", "1.0.0", false, null), cancellationToken);

        await Assert.That(provider.CachedEntryCount).IsEqualTo(0);
    }

    /// <summary>
    /// 验证改写缓存按总字节预算收敛
    /// </summary>
    [Test]
    public async Task Provider_Cache_IsBoundedByTotalBytes()
    {
        const long budget = 2_500_000;
        var body = new string('x', 1024 * 1024);
        var raw = new MemoryFileProvider(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["/demo/a.html"] = "<html><body><a href=\"/guide/a\">" + body + "</a></body></html>",
            ["/demo/b.html"] = "<html><body><a href=\"/guide/b\">" + body + "</a></body></html>",
            ["/demo/c.html"] = "<html><body><a href=\"/guide/c\">" + body + "</a></body></html>"
        });
        var registry = new TestHelpers.FakeRouteRegistry();
        registry.Records.Add(CreateRecord(FurionPluginMountSlot.Plugin, "app", ["/guide/"]));
        var options = new FurionOptions();
        var accessor = new HttpContextAccessor();
        var html = new FurionPluginHtmlBaseFileProvider(raw, registry, options, accessor);
        var provider = new FurionFrontendAssetRewriteFileProvider(html, registry, options, accessor, maxCachedBytes: budget);

        _ = Read(provider.GetFileInfo("/demo/a.html"));
        _ = Read(provider.GetFileInfo("/demo/b.html"));
        _ = Read(provider.GetFileInfo("/demo/c.html"));

        await Assert.That(provider.CachedBytes).IsLessThanOrEqualTo(budget);
        await Assert.That(provider.CachedEntryCount).IsLessThanOrEqualTo(2);
    }

    /// <summary>
    /// 构造指定槽位的插件记录
    /// </summary>
    /// <param name="mount">挂载槽位</param>
    /// <param name="basePath">前端基路径</param>
    /// <param name="rewritePaths">根路径改写声明</param>
    /// <returns>插件记录</returns>
    private static FurionPluginRecord CreateRecord(FurionPluginMountSlot mount, string basePath, IReadOnlyList<string> rewritePaths) => new()
    {
        PluginId = "demo",
        Manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Entry = "demo.dll",
            MountAt = mount,
            Frontend = new FurionPluginFrontend
            {
                Path = "/demo",
                Entry = "index.html",
                BasePath = basePath,
                RewritePaths = rewritePaths
            }
        },
        State = FurionPluginState.Enabled,
        InstallPath = "demo",
        InstalledAtUtc = DateTimeOffset.UnixEpoch
    };

    /// <summary>
    /// 构造根前端插件记录
    /// </summary>
    /// <param name="rewritePaths">根路径改写声明</param>
    /// <returns>根前端插件记录</returns>
    private static FurionPluginRecord CreateRootRecord(IReadOnlyList<string> rewritePaths) => new()
    {
        PluginId = "root-demo",
        Manifest = new FurionPluginManifest
        {
            Id = "root-demo",
            Name = "root-demo",
            Version = "1.0.0",
            Entry = "root-demo.dll",
            MountAt = FurionPluginMountSlot.Root,
            Frontend = new FurionPluginFrontend
            {
                Path = "/",
                Entry = "index.html",
                RewritePaths = rewritePaths
            }
        },
        State = FurionPluginState.Enabled,
        InstallPath = "root-demo",
        InstalledAtUtc = DateTimeOffset.UnixEpoch
    };

    /// <summary>
    /// 读取文件信息内容
    /// </summary>
    /// <param name="info">文件信息</param>
    /// <returns>文本内容</returns>
    private static string Read(IFileInfo info)
    {
        using var stream = info.CreateReadStream();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// 统计读取次数的内存文件提供器
    /// </summary>
    /// <param name="contents">路径与内容对照表</param>
    private sealed class MemoryFileProvider(Dictionary<string, string> contents) : IFileProvider
    {
        /// <summary>
        /// 每个路径的打开文件流次数
        /// </summary>
        private readonly Dictionary<string, int> _readCounts = new(StringComparer.Ordinal);

        /// <summary>
        /// 取指定路径的读取次数
        /// </summary>
        /// <param name="subpath">相对路径</param>
        /// <returns>读取次数</returns>
        public int ReadCount(string subpath) => _readCounts.GetValueOrDefault(subpath);

        /// <inheritdoc />
        public IDirectoryContents GetDirectoryContents(string subpath) => NotFoundDirectoryContents.Singleton;

        /// <inheritdoc />
        public IFileInfo GetFileInfo(string subpath) =>
            contents.TryGetValue(subpath, out var content)
                ? new MemoryFileInfo(this, subpath, content)
                : new NotFoundFileInfo(subpath);

        /// <inheritdoc />
        public IChangeToken Watch(string filter) => NullChangeToken.Singleton;

        /// <summary>
        /// 内存文件信息
        /// </summary>
        /// <param name="owner">所属提供器</param>
        /// <param name="subpath">相对路径</param>
        /// <param name="content">文件文本</param>
        private sealed class MemoryFileInfo(MemoryFileProvider owner, string subpath, string content) : IFileInfo
        {
            /// <inheritdoc />
            public bool Exists => true;

            /// <inheritdoc />
            public long Length => Encoding.UTF8.GetByteCount(content);

            /// <inheritdoc />
            public string? PhysicalPath => null;

            /// <inheritdoc />
            public string Name => Path.GetFileName(subpath);

            /// <inheritdoc />
            public DateTimeOffset LastModified => DateTimeOffset.UnixEpoch;

            /// <inheritdoc />
            public bool IsDirectory => false;

            /// <inheritdoc />
            public Stream CreateReadStream()
            {
                owner._readCounts[subpath] = owner._readCounts.GetValueOrDefault(subpath) + 1;
                return new MemoryStream(Encoding.UTF8.GetBytes(content), writable: false);
            }
        }
    }
}
