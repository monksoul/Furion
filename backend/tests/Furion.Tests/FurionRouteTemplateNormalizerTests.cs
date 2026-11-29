// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;

namespace Furion.Tests;

/// <summary>
/// 路由模板规范化测试
/// </summary>
/// <remarks>
/// 忽略参数名与大小写，保留约束、默认值与 catch-all 形状。
/// </remarks>
public sealed class FurionRouteTemplateNormalizerTests
{
    /// <summary>
    /// 验证 catch-all 参数名不影响归一结果
    /// </summary>
    [Test]
    public async Task Normalize_CatchAll_IgnoresParameterName()
    {
        await Assert.That(FurionRouteTemplateNormalizer.Normalize("{*b}")).IsEqualTo(FurionRouteTemplateNormalizer.Normalize("{*a}"));
        await Assert.That(FurionRouteTemplateNormalizer.Normalize("{*path}")).IsEqualTo("{*}");
        await Assert.That(FurionRouteTemplateNormalizer.Normalize("{*path:int}")).IsEqualTo("{*:int}");
    }

    /// <summary>
    /// 验证普通参数名与大小写不影响归一结果
    /// </summary>
    [Test]
    public async Task Normalize_NormalParameter_IgnoresNameAndCase()
    {
        await Assert.That(FurionRouteTemplateNormalizer.Normalize("/orders/{name:int}")).IsEqualTo(FurionRouteTemplateNormalizer.Normalize("/Orders/{id:int}"));
    }
}
