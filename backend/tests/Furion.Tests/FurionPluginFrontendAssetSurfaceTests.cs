// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Web.Frontend;

namespace Furion.Tests;

/// <summary>
/// 插件前端静态资源暴露面的测试集合
/// </summary>
/// <remarks>
/// 前端目录匿名可读，但构建残留与部署配置一律不外发。
/// 插件把编译输出整目录拷进前端目录时，这些文件同样不该被下载。
/// </remarks>
public sealed class FurionPluginFrontendAssetSurfaceTests
{
    /// <summary>
    /// 构建残留、符号、文档与部署配置一律不外发
    /// </summary>
    /// <param name="assetPath">逻辑资源路径</param>
    [Test]
    [Arguments("app.js.map")]
    [Arguments("nested/app.js.map")]
    [Arguments("MyPlugin.pdb")]
    [Arguments("docs.xml")]
    [Arguments("web.config")]
    [Arguments("runtime.log")]
    [Arguments("MyPlugin.csproj")]
    [Arguments("MyPlugin.csproj.user")]
    [Arguments(".env")]
    [Arguments(".env.local")]
    [Arguments("appsettings.json")]
    [Arguments("appsettings.Production.json")]
    [Arguments("MyPlugin.deps.json")]
    public async Task IsDeniedAsset_RejectsBuildResidueAndConfiguration(string assetPath) =>
        await Assert.That(FurionFrontendAssetPolicy.IsDeniedAsset(assetPath)).IsTrue().Because($"'{assetPath}' must not be downloadable anonymously.");

    /// <summary>
    /// 站点资源照常放行
    /// </summary>
    /// <param name="assetPath">逻辑资源路径</param>
    [Test]
    [Arguments("app.js")]
    [Arguments("_next/static/chunks/main.js")]
    [Arguments("styles/site.css")]
    [Arguments("logo.png")]
    [Arguments("blazor.boot.json")]
    [Arguments("manifest.webmanifest")]
    [Arguments("dotnet.wasm")]
    [Arguments("index.html")]
    public async Task IsDeniedAsset_AllowsSiteAssets(string assetPath) =>
        await Assert.That(FurionFrontendAssetPolicy.IsDeniedAsset(assetPath)).IsFalse().Because($"'{assetPath}' is a site asset and must be served.");

    /// <summary>
    /// 验证插件槽提供器直接拒绝部署配置
    /// </summary>
    /// <remarks>
    /// 中间件之外还有直接向提供器取文件的路径，如文件版本提供器，
    /// 拒绝名单必须在提供器层同样生效，不能只有中间件一层。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PluginMountProvider_DeniedAsset_ReturnsNotFound(CancellationToken cancellationToken)
    {
        using var testContext = new RegistryTestContext();
        await testContext.InstallAsync(new FurionPluginManifest
        {
            Id = "demo",
            Name = "演示",
            Version = "1.0.0",
            Shape = FurionPluginShape.Frontend,
            Frontend = new FurionPluginFrontend { Path = "wwwroot", Entry = "index.html" }
        });
        var root = Path.Combine(testContext.Storage.GetInstallPath("demo"), "wwwroot");
        Directory.CreateDirectory(root);
        await File.WriteAllTextAsync(Path.Combine(root, "app.js"), "console.log(1);", cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(root, "appsettings.json"), "{}", cancellationToken);
        var provider = new FurionPluginMountFileProvider(testContext.Registry, testContext.Bus, testContext.Admin);

        await Assert.That(provider.GetFileInfo("demo/app.js").Exists).IsTrue();
        await Assert.That(provider.GetFileInfo("demo/appsettings.json").Exists).IsFalse()
            .Because("the provider itself must refuse deployment configuration when called directly.");
        await Assert.That(provider.GetDirectoryContents("demo").Exists).IsTrue();
    }

    /// <summary>
    /// 预压缩副本按去掉压缩后缀后的名字判定
    /// </summary>
    [Test]
    public async Task StripPrecompressedSuffix_RemovesCompressionSuffix()
    {
        await Assert.That(FurionFrontendAssetPolicy.StripPrecompressedSuffix("app.js.br")).IsEqualTo("app.js");
        await Assert.That(FurionFrontendAssetPolicy.StripPrecompressedSuffix("app.js.gz")).IsEqualTo("app.js");
        await Assert.That(FurionFrontendAssetPolicy.StripPrecompressedSuffix("app.js")).IsEqualTo("app.js");
    }

    /// <summary>
    /// 预压缩副本按去掉压缩后缀后的逻辑资源名判定
    /// </summary>
    [Test]
    public async Task IsDeniedAssetPath_StripsPrecompressedSuffix()
    {
        await Assert.That(FurionFrontendAssetPolicy.IsDeniedAssetPath("app.js.map.br")).IsTrue();
        await Assert.That(FurionFrontendAssetPolicy.IsDeniedAssetPath("app.js.br")).IsFalse();
    }
}
