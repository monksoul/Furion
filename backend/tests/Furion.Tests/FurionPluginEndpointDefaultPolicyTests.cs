// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;

namespace Furion.Tests;

/// <summary>
/// 插件端点授权默认策略的测试
/// </summary>
/// <remarks>
/// 清单声明式端点必须显式声明授权意图，不再有隐式默认。
/// 控制器与最小 API 保持原生匿名默认，不在本类覆盖。
/// </remarks>
public sealed class FurionPluginEndpointDefaultPolicyTests
{
    /// <summary>
    /// 清单端点没有声明 anonymous、permission 或互调面时被拒绝
    /// </summary>
    [Test]
    public async Task ManifestEndpoint_WithoutAuthorizationChoice_IsRejected()
    {
        var manifest = CreateManifest(new FurionPluginEndpoint { Method = "GET", Path = "/plain", Text = "x" });

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("must declare 'anonymous'", StringComparison.Ordinal));
    }

    /// <summary>
    /// 显式把 anonymous 写成 false 的清单端点被接受
    /// </summary>
    [Test]
    public async Task ManifestEndpoint_AnonymousFalse_IsAccepted()
    {
        var manifest = CreateManifest(new FurionPluginEndpoint { Method = "GET", Path = "/login-only", Text = "x", Anonymous = false });

        await Assert.That(FurionPluginManifestParser.Validate(manifest)).IsEmpty();
    }

    /// <summary>
    /// 清单端点同时声明 anonymous 与 permission 时被拒绝
    /// </summary>
    [Test]
    public async Task ManifestEndpoint_AnonymousAndPermissionTogether_IsRejected()
    {
        var manifest = CreateManifest(new FurionPluginEndpoint { Method = "GET", Path = "/both", Text = "x", Anonymous = true, Permission = "demo.read" });

        var errors = FurionPluginManifestParser.Validate(manifest);

        await Assert.That(errors).Contains(error => error.Contains("cannot declare both 'anonymous' and 'permission'", StringComparison.Ordinal));
    }

    /// <summary>
    /// 创建只含一个端点的最小清单
    /// </summary>
    /// <param name="endpoint">待校验端点</param>
    /// <returns>插件清单</returns>
    private static FurionPluginManifest CreateManifest(FurionPluginEndpoint endpoint) => new()
    {
        Id = "demo",
        Name = "demo",
        Version = "1.0.0",
        Entry = "demo.dll",
        Endpoints = [endpoint]
    };
}
