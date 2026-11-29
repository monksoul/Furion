// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;

namespace Furion.Tests;

/// <summary>
/// 平台保留路径判定的对抗用例
/// </summary>
/// <remarks>
/// 判定必须按路径段比较，不能按字符串前缀比较。
/// 插件中间件与根前端静态文件都靠这条判定避让大脑、管理面与固定进程槽。
/// </remarks>
public sealed class FurionReservedPathPolicyTests
{
    /// <summary>
    /// 统一路由前缀
    /// </summary>
    private const string RoutePrefix = "/furion";

    /// <summary>
    /// 验证保留前缀识别按路径段边界生效
    /// </summary>
    /// <param name="path">请求路径</param>
    /// <param name="expected">期望结果</param>
    [Test]
    [Arguments("/furion", true)]
    [Arguments("/furion/", true)]
    [Arguments("/furion/plugins", true)]
    [Arguments("/FURION/plugins", true)]
    [Arguments("/furionx", false)]
    [Arguments("/furion-x/plugins", false)]
    [Arguments("/plugin/furion", false)]
    [Arguments("/api", true)]
    [Arguments("/api/plugins", true)]
    [Arguments("/apix", false)]
    [Arguments("/_plugins", false)]
    [Arguments("/_plugins/demo/index.html", false)]
    [Arguments("/_pluginsx", false)]
    [Arguments("/furion/-/demo", true)]
    [Arguments("/", false)]
    [Arguments("", false)]
    public async Task IsPlatformPath_MatchesBySegment(string path, bool expected)
    {
        await Assert.That(FurionReservedPathPolicy.IsPlatformPath(new PathString(path), RoutePrefix)).IsEqualTo(expected);
    }

    /// <summary>
    /// 验证相对路径形式与带斜杠形式判定一致
    /// </summary>
    /// <param name="relativePath">相对路径</param>
    /// <param name="expected">期望结果</param>
    [Test]
    [Arguments("furion", true)]
    [Arguments("furion/plugins", true)]
    [Arguments("/furion/plugins", true)]
    [Arguments("furionx", false)]
    [Arguments("demo/index.html", false)]
    public async Task IsPlatformPath_RelativeOverload_MatchesAbsoluteForm(string relativePath, bool expected)
    {
        await Assert.That(FurionReservedPathPolicy.IsPlatformPath(relativePath, RoutePrefix)).IsEqualTo(expected);
    }

    /// <summary>
    /// 验证统一路由前缀为空时拒绝判定
    /// </summary>
    [Test]
    public async Task IsPlatformPath_EmptyRoutePrefix_Throws()
    {
        var exception = (await Assert.That(() => FurionReservedPathPolicy.IsPlatformPath(new PathString("/furion"), " ")).ThrowsExactly<ArgumentException>())!;

        await Assert.That(exception.ParamName).IsEqualTo("routePrefix");
    }
}
