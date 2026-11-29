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
/// 插件 HTML base 注入的读取次数测试
/// </summary>
/// <remarks>
/// 注入结果按文件最后修改时间与长度缓存，同一路径的后续请求不再打开文件流。
/// 缓存总量按字节预算与最近最少使用顺序收敛，插件释放时整插件驱逐。
/// </remarks>
public sealed class FurionPluginHtmlBaseFileProviderTests
{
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
            InstalledAt = DateTimeOffset.UnixEpoch
        });
        var provider = new FurionPluginHtmlBaseFileProvider(file, registry, new FurionOptions(), new HttpContextAccessor());

        var first = Read(provider.GetFileInfo("/demo/index.html"));
        var second = Read(provider.GetFileInfo("/demo/index.html"));

        await Assert.That(file.ReadCount).IsEqualTo(1);
        await Assert.That(second).IsEqualTo(first);
        await Assert.That(first).Contains("<base").WithComparison(StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 不同挂载槽位的入口 HTML 基地址与公开路由前缀一致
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
    /// 验证注入结果缓存按总字节预算收敛而不是按条数
    /// </summary>
    /// <remarks>
    /// 三个 1 MiB 级入口 HTML 在 2.5 MiB 预算下最多保留两份。
    /// 读取顺序即最近使用顺序，预算不足时先驱逐最早使用的那份。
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
    /// 验证插件卸载事件驱逐该插件的注入结果缓存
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
    /// 构造指定填充字符的 1 MiB 级入口 HTML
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
        InstalledAt = DateTimeOffset.UnixEpoch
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
    /// 按路径取内容并统计每路径读取次数的内存文件提供器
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
