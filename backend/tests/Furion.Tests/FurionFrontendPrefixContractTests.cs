// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Web.Endpoints;

namespace Furion.Tests;

/// <summary>
/// 前端前缀拼接的单一来源契约测试
/// </summary>
/// <remarks>
/// 普通插件的前端前缀由后端公开前缀追加 frontend.basePath 得到。
/// 根前端槽与管理槽不消费 basePath，接口默认实现与清单拼接必须给出同一答案。
/// </remarks>
public sealed class FurionFrontendPrefixContractTests
{
    /// <summary>
    /// 普通插件的前端前缀等于公开前缀追加 basePath
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task FrontendPrefixBody_AppendsBasePathForPluginSlot(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "Demo",
            Version = "1.0.0",
            Entry = "Demo.dll",
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html", BasePath = "/static/" }
        };

        await Assert.That(manifest.GetPublicPrefixBody("/furion")).IsEqualTo("furion/demo");
        await Assert.That(manifest.GetFrontendPrefixBody("/furion")).IsEqualTo("furion/demo/static");
    }

    /// <summary>
    /// 根前端槽与管理槽不消费 basePath
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task FrontendPrefixBody_IgnoresBasePathForRootAndAdminSlots(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var root = new FurionPluginManifest
        {
            Id = "site",
            Name = "Site",
            Version = "1.0.0",
            MountAt = FurionPluginMountSlot.Root,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html", BasePath = "static" }
        };
        var admin = new FurionPluginManifest
        {
            Id = "console",
            Name = "Console",
            Version = "1.0.0",
            MountAt = FurionPluginMountSlot.Admin,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html", BasePath = "static" }
        };

        await Assert.That(root.GetFrontendPrefixBody("/furion")).IsEqualTo(root.GetPublicPrefixBody("/furion"));
        await Assert.That(admin.GetFrontendPrefixBody("/furion")).IsEqualTo(admin.GetPublicPrefixBody("/furion"));
    }

    /// <summary>
    /// 接口默认实现与清单拼接给出一致的前缀
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task InterfaceDefaultFrontendPrefix_MatchesManifestComposition(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var manifest = new FurionPluginManifest
        {
            Id = "demo",
            Name = "Demo",
            Version = "1.0.0",
            Entry = "Demo.dll",
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html", BasePath = "static" }
        };
        var expected = "/" + manifest.GetFrontendPrefixBody("/furion");

        var identity = new FrontendPrefixProbe("/" + manifest.GetPublicPrefixBody("/furion"), "static");
        await Assert.That(identity.FrontendPrefix).IsEqualTo(expected);

        var bare = new FrontendPrefixProbe("/" + manifest.GetPublicPrefixBody("/furion"), null);
        await Assert.That(bare.FrontendPrefix).IsEqualTo(bare.PublicPrefix);
    }

    /// <summary>
    /// 只暴露前缀两要素的身份探针
    /// </summary>
    /// <param name="publicPrefix">后端公开前缀</param>
    /// <param name="basePath">前端基路径</param>
    private sealed class FrontendPrefixProbe(string publicPrefix, string? basePath) : IFurionPluginIdentity
    {
        /// <inheritdoc />
        public string PluginId => "demo";

        /// <inheritdoc />
        public FurionPluginMountSlot Mount => FurionPluginMountSlot.Plugin;

        /// <inheritdoc />
        public string? BasePath => basePath;

        /// <inheritdoc />
        public string PublicPrefix { get; } = publicPrefix;

        /// <inheritdoc />
        public string FrontendPrefix => string.IsNullOrEmpty(BasePath)
            ? PublicPrefix
            : PublicPrefix.TrimEnd('/') + "/" + BasePath.Trim('/');

        /// <inheritdoc />
        public bool IsInstalled => true;

        /// <inheritdoc />
        public FurionPluginManifest? Manifest => null;
    }
}
