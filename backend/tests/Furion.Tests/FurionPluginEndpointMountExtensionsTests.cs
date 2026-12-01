// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Web.Endpoints;

namespace Furion.Tests;

/// <summary>
/// 验证插件公开前缀拼接的单元测试
/// </summary>
/// <remarks>
/// 槽位决定公开前缀，前端静态资源子路径不参与后端路由。
/// 根前端槽占据宿主根地址。
/// </remarks>
public sealed class FurionPluginEndpointMountExtensionsTests
{
    /// <summary>
    /// 验证普通插件槽前缀
    /// </summary>
    [Test]
    public async Task PluginMount_ReturnsPluginPrefix()
        => await Assert.That(Manifest().GetPublicPrefixBody(FurionDefaults.RoutePrefix)).IsEqualTo("furion/demo");

    /// <summary>
    /// 验证根前端槽前缀为空
    /// </summary>
    [Test]
    public async Task RootMount_ReturnsEmptyPrefix()
        => await Assert.That(Manifest(FurionPluginMountSlot.Root, basePath: "console").GetPublicPrefixBody(FurionDefaults.RoutePrefix)).IsEmpty();

    /// <summary>
    /// 验证管理前端槽前缀
    /// </summary>
    [Test]
    public async Task AdminMount_ReturnsAdminPrefix()
        => await Assert.That(Manifest(FurionPluginMountSlot.Admin).GetPublicPrefixBody(FurionDefaults.RoutePrefix)).IsEqualTo("furion");

    /// <summary>
    /// 验证进程型固定槽与普通插件共用统一前缀并多一个保留段
    /// </summary>
    [Test]
    public async Task FixedMount_ReturnsUnifiedPrefixWithReservedSegment()
    {
        await Assert.That(Manifest(FurionPluginMountSlot.Fixed).GetPublicPrefixBody("/apps")).IsEqualTo("apps/-/demo");
        await Assert.That(Manifest(FurionPluginMountSlot.Fixed).GetPublicPrefixBody(FurionDefaults.RoutePrefix)).IsEqualTo("furion/-/demo");
    }

    /// <summary>
    /// 验证前端静态资源子路径不进入插件公开前缀
    /// </summary>
    [Test]
    public async Task PluginMountWithBasePath_IgnoresBasePath()
        => await Assert.That(Manifest(basePath: "console").GetPublicPrefixBody(FurionDefaults.RoutePrefix)).IsEqualTo("furion/demo");

    /// <summary>
    /// 验证前端前缀独立追加静态资源子路径
    /// </summary>
    [Test]
    public async Task PluginMountWithBasePath_FrontendPrefixAppendsBasePath()
        => await Assert.That(Manifest(basePath: "console").GetFrontendPrefixBody(FurionDefaults.RoutePrefix)).IsEqualTo("furion/demo/console");

    /// <summary>
    /// 验证自定义前缀同时移动普通插件与管理槽
    /// </summary>
    [Test]
    public async Task CustomPrefix_MovesPluginAndAdminButNotRoot()
    {
        await Assert.That(Manifest().GetPublicPrefixBody("/apps")).IsEqualTo("apps/demo");
        await Assert.That(Manifest(FurionPluginMountSlot.Admin).GetPublicPrefixBody("/apps")).IsEqualTo("apps");
        await Assert.That(Manifest(FurionPluginMountSlot.Root, basePath: "console").GetPublicPrefixBody("/apps")).IsEmpty();

        var metadata = new FurionPluginEndpointMetadata(
            "demo",
            Mount: FurionPluginMountSlot.Admin,
            RoutePrefix: "/apps");
        await Assert.That(metadata.ScopePath("app.css")).IsEqualTo("/apps/app.css");
    }

    /// <summary>
    /// 验证后端作用域地址只带插件槽，不含前端静态资源子路径
    /// </summary>
    [Test]
    public async Task ScopePath_PluginMount_IgnoresBasePath()
    {
        var metadata = new FurionPluginEndpointMetadata("demo");
        await Assert.That(metadata.ScopePath("app.css")).IsEqualTo("/furion/demo/app.css");
    }

    /// <summary>
    /// 验证前端静态资源地址带子路径，后端作用域地址不带
    /// </summary>
    [Test]
    public async Task ScopeAssetPath_PluginMount_AppendsFrontendBasePath()
    {
        var metadata = new FurionPluginEndpointMetadata("demo");
        await Assert.That(metadata.ScopeAssetPath("app.css", "console")).IsEqualTo("/furion/demo/console/app.css");
        await Assert.That(metadata.ScopePath("app.css")).IsEqualTo("/furion/demo/app.css");
    }

    /// <summary>
    /// 验证根前端槽作用域资产地址不带任何前缀段
    /// </summary>
    [Test]
    public async Task ScopePath_RootMount_ReturnsRootRelativeAddress()
    {
        var metadata = new FurionPluginEndpointMetadata("demo", Mount: FurionPluginMountSlot.Root);
        await Assert.That(metadata.ScopePath("app.css")).IsEqualTo("/app.css");
    }

    /// <summary>
    /// 构造清单
    /// </summary>
    /// <param name="mountAt">路由挂载位置，默认插件自有前缀</param>
    /// <param name="basePath">前端静态资源子路径，默认空</param>
    /// <returns>插件清单</returns>
    private static FurionPluginManifest Manifest(FurionPluginMountSlot mountAt = FurionPluginMountSlot.Plugin, string? basePath = null) => new()
    {
        Id = "demo",
        Name = "demo",
        Version = "1.0.0",
        MountAt = mountAt,
        Frontend = basePath is null ? null : new FurionPluginFrontend { Entry = "index.html", Path = "wwwroot", BasePath = basePath }
    };
}
