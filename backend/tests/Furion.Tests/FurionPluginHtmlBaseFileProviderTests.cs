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
/// 插件 HTML base 注入的缓存测试
/// </summary>
/// <remarks>
/// 同一路径的后续请求复用缓存，不再打开文件流。
/// 插件卸载时按插件驱逐缓存条目。
/// </remarks>
public sealed class FurionPluginHtmlBaseFileProviderTests
{
    /// <summary>
    /// 验证深链回退返回入口页时仍注入插件基地址
    /// </summary>
    [Test]
    public async Task DeepLinkFallback_InjectsBase()
    {
        var file = new CountingFileProvider("<html><head><title>demo</title></head><body></body></html>");
        var registry = new TestHelpers.FakeRouteRegistry();
        registry.Records.Add(CreateRecord(FurionPluginMountSlot.Plugin));
        var provider = new FurionPluginHtmlBaseFileProvider(file, registry, new FurionOptions(), new HttpContextAccessor());

        var html = Read(provider.GetFileInfo("/demo/Page/About"));

        await Assert.That(html).Contains("<base href=\"/furion/demo/app/\">")
            .Because("a deep-link fallback serves the entry HTML and still needs the absolute plugin base.");
        await Assert.That(html).DoesNotContain(FurionHtmlBaseInjector.RoutePrefixMetaName);
    }

    /// <summary>
    /// 验证同一路径第二次请求不再重读文件
    /// </summary>
    [Test]
    public async Task SecondRequest_ReadsFileOnce()
    {
        var file = new CountingFileProvider("<html><head><title>demo</title></head><body></body></html>");
        var registry = new TestHelpers.FakeRouteRegistry();
        registry.Records.Add(new FurionPluginRecord
        {
            PluginId = "demo",
            Manifest = new FurionPluginManifest
            {
                Id = "demo",
                Name = "demo",
                Version = "1.0.0",
                Entry = "demo.dll",
                Frontend = new FurionPluginFrontend { Path = "/demo", Entry = "index.html" }
            },
            State = FurionPluginState.Enabled,
            InstallPath = "demo",
            InstalledAtUtc = DateTimeOffset.UnixEpoch
        });
        var provider = new FurionPluginHtmlBaseFileProvider(file, registry, new FurionOptions(), new HttpContextAccessor());

        var first = Read(provider.GetFileInfo("/demo/index.html"));
        var second = Read(provider.GetFileInfo("/demo/index.html"));

        await Assert.That(file.ReadCount).IsEqualTo(1);
        await Assert.That(second).IsEqualTo(first);
        await Assert.That(first).Contains("<base").WithComparison(StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 验证深链回退复用入口页的注入缓存
    /// </summary>
    [Test]
    public async Task DeepLinkFallback_ReusesEntryCacheEntry()
    {
        var file = new CountingFileProvider("<html><head><title>demo</title></head><body></body></html>");
        var registry = new TestHelpers.FakeRouteRegistry();
        registry.Records.Add(CreateRecord(FurionPluginMountSlot.Plugin));
        var provider = new FurionPluginHtmlBaseFileProvider(file, registry, new FurionOptions(), new HttpContextAccessor());

        _ = Read(provider.GetFileInfo("/demo/index.html"));
        _ = Read(provider.GetFileInfo("/demo/Page/About"));

        await Assert.That(file.ReadCount).IsEqualTo(1)
            .Because("deep links of the same SPA entry must reuse the injected entry cache instead of re-reading and re-encoding per subpath");
        await Assert.That(provider.CachedHtmlEntryCount).IsEqualTo(1);
    }

    /// <summary>
    /// 验证入口 HTML 基地址随挂载槽位变化
    /// </summary>
    /// <param name="mount">挂载槽位</param>
    /// <param name="expected">期望基地址</param>
    [Test]
    [Arguments(FurionPluginMountSlot.Plugin, "/furion/demo/app/")]
    [Arguments(FurionPluginMountSlot.Admin, "/furion/")]
    [Arguments(FurionPluginMountSlot.Root, "/")]
    [Arguments(FurionPluginMountSlot.Fixed, "/furion/-/demo/")]
    public async Task BaseHref_MatchesMountSlot(FurionPluginMountSlot mount, string expected)
    {
        var file = new CountingFileProvider("<html><head><title>demo</title></head><body></body></html>");
        var registry = new TestHelpers.FakeRouteRegistry();
        registry.Records.Add(CreateRecord(mount));
        var provider = new FurionPluginHtmlBaseFileProvider(file, registry, new FurionOptions(), new HttpContextAccessor());

        var html = Read(provider.GetFileInfo("/demo/index.html"));

        await Assert.That(html).Contains($"<base href=\"{expected}\">");
    }

    /// <summary>
    /// 验证管理槽真实请求路径注入管理槽基地址
    /// </summary>
    [Test]
    public async Task AdminMount_LocalePath_InjectsAdminBase()
    {
        var file = new CountingFileProvider("<html><head><title>demo</title></head><body></body></html>");
        var registry = new TestHelpers.FakeRouteRegistry { AdminMount = CreateRecord(FurionPluginMountSlot.Admin) };
        var provider = new FurionPluginHtmlBaseFileProvider(file, registry, new FurionOptions(), new HttpContextAccessor());

        var html = Read(provider.GetFileInfo("/zh-CN/overview/index.html"));

        await Assert.That(html).Contains("<base href=\"/furion/\">");
        await Assert.That(html).DoesNotContain(FurionHtmlBaseInjector.RoutePrefixMetaName);
    }

    /// <summary>
    /// 验证根槽直接访问本地化页面时注入宿主根基地址与路由前缀
    /// </summary>
    [Test]
    public async Task RootMount_LocalePage_InjectsRootBase()
    {
        var file = new CountingFileProvider("<html><head><title>demo</title></head><body><script src=\"./_next/static/chunks/app.js\"></script></body></html>");
        var registry = new TestHelpers.FakeRouteRegistry { RootMount = CreateRecord(FurionPluginMountSlot.Root) };
        var provider = new FurionPluginHtmlBaseFileProvider(file, registry, new FurionOptions(), new HttpContextAccessor(), slot: FurionPluginMountSlot.Root);

        var html = Read(provider.GetFileInfo("/zh-CN/packages/index.html"));

        await Assert.That(html).Contains("<base href=\"/\">")
            .Because("a root slot page needs the host root base so relative assets resolve from the root.");
        await Assert.That(html).Contains("<meta name=\"furion-route-prefix\" content=\"/furion\">");
        await Assert.That(html).Contains("./_next/static/chunks/app.js");
    }

    /// <summary>
    /// 验证根槽自定义路由前缀与请求基址写入路由前缀 meta
    /// </summary>
    [Test]
    public async Task RootMount_CustomPrefixWithPathBase_InjectsRoutePrefixMeta()
    {
        var file = new CountingFileProvider("<html><head><title>demo</title><meta name=\"furion-route-prefix\" content=\"/old\"></head><body></body></html>");
        var registry = new TestHelpers.FakeRouteRegistry { RootMount = CreateRecord(FurionPluginMountSlot.Root) };
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };
        accessor.HttpContext.Request.PathBase = "/market";
        var options = new FurionOptions { RoutePrefix = "/studio" };
        var provider = new FurionPluginHtmlBaseFileProvider(file, registry, options, accessor, slot: FurionPluginMountSlot.Root);

        var html = Read(provider.GetFileInfo("/zh-CN/packages/index.html"));

        await Assert.That(html).Contains("<meta name=\"furion-route-prefix\" content=\"/market/studio\">");
        await Assert.That(html).Contains("<base href=\"/market/\">");
        await Assert.That(html).DoesNotContain("content=\"/old\"");
    }

    /// <summary>
    /// 验证根槽不借用管理槽记录注入基地址
    /// </summary>
    [Test]
    public async Task RootSlot_AdminMountOnly_DoesNotInjectBase()
    {
        var file = new CountingFileProvider("<html><head><title>demo</title></head><body></body></html>");
        var registry = new TestHelpers.FakeRouteRegistry { AdminMount = CreateRecord(FurionPluginMountSlot.Admin) };
        var provider = new FurionPluginHtmlBaseFileProvider(file, registry, new FurionOptions(), new HttpContextAccessor(), slot: FurionPluginMountSlot.Root);

        var html = Read(provider.GetFileInfo("/zh-CN/packages/index.html"));

        await Assert.That(html).DoesNotContain("<base");
    }

    /// <summary>
    /// 验证模板默认根基址归一化为插件规范基址
    /// </summary>
    [Test]
    public async Task EntryHtml_DefaultRootBase_IsNormalizedToPluginBase()
    {
        var file = new CountingFileProvider("<html><head><base href=\"/\"><title>demo</title></head><body></body></html>");
        var registry = new TestHelpers.FakeRouteRegistry();
        registry.Records.Add(CreateRecord(FurionPluginMountSlot.Plugin));
        var provider = new FurionPluginHtmlBaseFileProvider(file, registry, new FurionOptions(), new HttpContextAccessor());

        var html = Read(provider.GetFileInfo("/demo/index.html"));

        await Assert.That(html).Contains("<base href=\"/furion/demo/app/\">");
        await Assert.That(html).DoesNotContain("<base href=\"/\">");
    }

    /// <summary>
    /// 验证模板默认相对基址归一化为插件规范基址
    /// </summary>
    [Test]
    public async Task EntryHtml_DefaultRelativeBase_IsNormalizedToPluginBase()
    {
        var file = new CountingFileProvider("<html><head><base href=\"./\"><title>demo</title></head><body></body></html>");
        var registry = new TestHelpers.FakeRouteRegistry();
        registry.Records.Add(CreateRecord(FurionPluginMountSlot.Plugin));
        var provider = new FurionPluginHtmlBaseFileProvider(file, registry, new FurionOptions(), new HttpContextAccessor());

        var html = Read(provider.GetFileInfo("/demo/index.html"));

        await Assert.That(html).Contains("<base href=\"/furion/demo/app/\">");
        await Assert.That(html).DoesNotContain("<base href=\"./\">");
    }

    /// <summary>
    /// 验证显式非默认基址保持不变
    /// </summary>
    [Test]
    public async Task EntryHtml_ExplicitBase_IsPreserved()
    {
        var file = new CountingFileProvider("<html><head><base href=\"/custom/\"><title>demo</title></head><body></body></html>");
        var registry = new TestHelpers.FakeRouteRegistry();
        registry.Records.Add(CreateRecord(FurionPluginMountSlot.Plugin));
        var provider = new FurionPluginHtmlBaseFileProvider(file, registry, new FurionOptions(), new HttpContextAccessor());

        var html = Read(provider.GetFileInfo("/demo/index.html"));

        await Assert.That(html).Contains("<base href=\"/custom/\">");
        await Assert.That(html).DoesNotContain("/furion/demo/app/");
    }

    /// <summary>
    /// 验证归一化默认基址时保留其他属性
    /// </summary>
    [Test]
    public async Task EntryHtml_DefaultBase_PreservesOtherAttributes()
    {
        var file = new CountingFileProvider("<html><head><base target=\"_blank\" href=\"/\" /><title>demo</title></head><body></body></html>");
        var registry = new TestHelpers.FakeRouteRegistry();
        registry.Records.Add(CreateRecord(FurionPluginMountSlot.Plugin));
        var provider = new FurionPluginHtmlBaseFileProvider(file, registry, new FurionOptions(), new HttpContextAccessor());

        var html = Read(provider.GetFileInfo("/demo/index.html"));

        await Assert.That(html).Contains("target=\"_blank\"");
        await Assert.That(html).Contains("href=\"/furion/demo/app/\"");
    }

    /// <summary>
    /// 验证无基址属性时补上规范基址
    /// </summary>
    [Test]
    public async Task EntryHtml_BaseWithoutHref_GetsCanonicalBase()
    {
        var file = new CountingFileProvider("<html><head><base target=\"_blank\"><title>demo</title></head><body></body></html>");
        var registry = new TestHelpers.FakeRouteRegistry();
        registry.Records.Add(CreateRecord(FurionPluginMountSlot.Plugin));
        var provider = new FurionPluginHtmlBaseFileProvider(file, registry, new FurionOptions(), new HttpContextAccessor());

        var html = Read(provider.GetFileInfo("/demo/index.html"));

        await Assert.That(html).Contains("target=\"_blank\"");
        await Assert.That(html).Contains("href=\"/furion/demo/app/\"");
    }

    /// <summary>
    /// 验证注入缓存按字节预算而非条数限制
    /// </summary>
    /// <remarks>
    /// 三个 1 MiB 级入口 HTML 在 2.5 MiB 预算下最多保留两份。
    /// 预算不足时先驱逐最早使用的那份。
    /// </remarks>
    [Test]
    public async Task HtmlCache_IsBoundedByTotalBytes()
    {
        const long budget = 2_500_000;
        var file = new BoundedCountingFileProvider(new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["/demo/a.html"] = Html('a'),
            ["/demo/b.html"] = Html('b'),
            ["/demo/c.html"] = Html('c')
        });
        var registry = new TestHelpers.FakeRouteRegistry();
        registry.Records.Add(CreateRecord(FurionPluginMountSlot.Plugin));
        var provider = new FurionPluginHtmlBaseFileProvider(file, registry, new FurionOptions(),
            new HttpContextAccessor(), maxCachedHtmlBytes: budget);

        _ = Read(provider.GetFileInfo("/demo/a.html"));
        _ = Read(provider.GetFileInfo("/demo/b.html"));
        _ = Read(provider.GetFileInfo("/demo/c.html"));

        await Assert.That(provider.CachedHtmlBytes).IsLessThanOrEqualTo(budget);
        await Assert.That(provider.CachedHtmlEntryCount).IsLessThanOrEqualTo(2);

        var readsBefore = file.ReadCount("/demo/a.html");
        _ = Read(provider.GetFileInfo("/demo/a.html"));

        await Assert.That(file.ReadCount("/demo/a.html")).IsGreaterThan(readsBefore);
        await Assert.That(provider.CachedHtmlBytes).IsLessThanOrEqualTo(budget);
    }

    /// <summary>
    /// 验证插件卸载事件驱逐注入结果缓存
    /// </summary>
    /// <remarks>
    /// 卸载后不得继续提供旧插件缓存内容，下一次读取必须回到内层文件提供器。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Unload_EvictsCachedHtml(CancellationToken cancellationToken)
    {
        var file = new CountingFileProvider("<html><head><title>demo</title></head><body></body></html>");
        var registry = new TestHelpers.FakeRouteRegistry();
        registry.Records.Add(CreateRecord(FurionPluginMountSlot.Plugin));
        var bus = new FurionEventBus(NullLogger<FurionEventBus>.Instance);
        var provider = new FurionPluginHtmlBaseFileProvider(file, registry, new FurionOptions(),
            new HttpContextAccessor(), bus);

        _ = Read(provider.GetFileInfo("/demo/index.html"));
        await Assert.That(provider.CachedHtmlEntryCount).IsEqualTo(1);

        await bus.PublishAsync(new FurionPluginUninstalledEvent("demo", "1.0.0", false, null), cancellationToken);

        var readsBefore = file.ReadCount;
        await Assert.That(provider.CachedHtmlEntryCount).IsEqualTo(0);
        _ = Read(provider.GetFileInfo("/demo/index.html"));
        await Assert.That(file.ReadCount).IsEqualTo(readsBefore + 1);
    }

    /// <summary>
    /// 验证源文件变化后旧缓存条目被移除
    /// </summary>
    [Test]
    public async Task ContentCache_StaleEntry_RemovedOnMismatch()
    {
        var cache = new FurionFrontendContentCache(1024);
        cache.Set("demo/index.html", DateTimeOffset.UnixEpoch, 4, new byte[4]);

        await Assert.That(cache.TryGet("demo/index.html", DateTimeOffset.UnixEpoch.AddSeconds(1), 4, out _)).IsFalse();
        await Assert.That(cache.Count).IsEqualTo(0);
        await Assert.That(cache.Bytes).IsEqualTo(0);
    }

    /// <summary>
    /// 构造 1 MiB 级入口 HTML
    /// </summary>
    /// <param name="fill">填充字符</param>
    /// <returns>HTML 文本</returns>
    private static string Html(char fill) =>
        "<html><head><title>demo</title></head><body>" + new string(fill, 1024 * 1024) + "</body></html>";

    /// <summary>
    /// 构造指定挂载槽位的插件记录
    /// </summary>
    /// <param name="mount">挂载槽位</param>
    /// <returns>插件记录</returns>
    private static FurionPluginRecord CreateRecord(FurionPluginMountSlot mount) => new()
    {
        PluginId = "demo",
        Manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "demo",
            Version = "1.0.0",
            Entry = "demo.dll",
            MountAt = mount,
            Frontend = new FurionPluginFrontend { Path = "/demo", Entry = "index.html", BasePath = "app" }
        },
        State = FurionPluginState.Enabled,
        InstallPath = "demo",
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
    /// <param name="html">HTML 内容</param>
    private sealed class CountingFileProvider(string html) : IFileProvider
    {
        /// <summary>
        /// 打开文件流次数
        /// </summary>
        public int ReadCount { get; private set; }

        /// <inheritdoc />
        public IDirectoryContents GetDirectoryContents(string subpath) => NotFoundDirectoryContents.Singleton;

        /// <inheritdoc />
        public IFileInfo GetFileInfo(string subpath) => new CountingFileInfo(this, html);

        /// <inheritdoc />
        public IChangeToken Watch(string filter) => NullChangeToken.Singleton;

        /// <summary>
        /// 计数文件信息
        /// </summary>
        /// <param name="owner">所属提供器</param>
        /// <param name="content">文件文本</param>
        private sealed class CountingFileInfo(CountingFileProvider owner, string content) : IFileInfo
        {
            /// <inheritdoc />
            public bool Exists => true;

            /// <inheritdoc />
            public long Length => Encoding.UTF8.GetByteCount(content);

            /// <inheritdoc />
            public string? PhysicalPath => null;

            /// <inheritdoc />
            public string Name => "index.html";

            /// <inheritdoc />
            public DateTimeOffset LastModified => DateTimeOffset.UnixEpoch;

            /// <inheritdoc />
            public bool IsDirectory => false;

            /// <inheritdoc />
            public Stream CreateReadStream()
            {
                owner.ReadCount++;
                return new MemoryStream(Encoding.UTF8.GetBytes(content), writable: false);
            }
        }
    }

    /// <summary>
    /// 统计每路径读取次数的内存文件提供器
    /// </summary>
    /// <param name="contents">路径与内容对照表</param>
    private sealed class BoundedCountingFileProvider(Dictionary<string, string> contents) : IFileProvider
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
                ? new CountingFileInfo(this, subpath, content)
                : new NotFoundFileInfo(subpath);

        /// <inheritdoc />
        public IChangeToken Watch(string filter) => NullChangeToken.Singleton;

        /// <summary>
        /// 统计单路径读取次数的文件信息
        /// </summary>
        /// <param name="owner">所属提供器</param>
        /// <param name="subpath">相对路径</param>
        /// <param name="content">文件文本</param>
        private sealed class CountingFileInfo(BoundedCountingFileProvider owner, string subpath, string content) : IFileInfo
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
