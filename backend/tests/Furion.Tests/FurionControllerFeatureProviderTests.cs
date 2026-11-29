// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;

namespace Furion.Tests;

/// <summary>
/// 原生控制器特性提供器测试
/// </summary>
/// <remarks>
/// 标记规则矩阵。
/// 普通类即控制器，抽象类、开放泛型类、非公开类与 NonController 标记类一律拒绝，原生判定不受影响。
/// </remarks>
public sealed class FurionControllerFeatureProviderTests
{
    /// <summary>
    /// 验证标记类与原生控制器一并入列
    /// </summary>
    [Test]
    public async Task PopulateFeature_AcceptsMarkedAndNativeControllers()
    {
        var feature = Populate();

        await Assert.That(feature.Controllers).Contains(static type => type.AsType() == typeof(FurionControllerFixture));
        await Assert.That(feature.Controllers).Contains(static type => type.AsType() == typeof(FurionControllerNamedFixture));
        await Assert.That(feature.Controllers).Contains(static type => type.AsType() == typeof(FurionControllerClassicFixture));
    }

    /// <summary>
    /// 验证拒绝矩阵
    /// </summary>
    [Test]
    public async Task PopulateFeature_RejectsUnsupportedTypes()
    {
        var feature = Populate();

        await Assert.That(feature.Controllers).DoesNotContain(static type => type.AsType() == typeof(FurionControllerAbstractFixture));
        await Assert.That(feature.Controllers).DoesNotContain(static type => type.AsType() == typeof(FurionControllerGenericFixture<>));
        await Assert.That(feature.Controllers).DoesNotContain(static type => type.AsType() == typeof(FurionControllerExcludedFixture));
        await Assert.That(feature.Controllers).DoesNotContain(static type => type.AsType() == typeof(FurionControllerInternalFixture));
        await Assert.That(feature.Controllers).DoesNotContain(static type => type.AsType() == typeof(FurionControllerUnmarkedFixture));
        await Assert.That(feature.Controllers).DoesNotContain(static type => type.AsType() == typeof(FurionControllerClassicExcludedFixture));
    }

    /// <summary>
    /// 验证空部件集合不产生控制器
    /// </summary>
    [Test]
    public async Task PopulateFeature_WithoutParts_IsEmpty()
    {
        var feature = new ControllerFeature();

        new FurionControllerFeatureProvider().PopulateFeature([], feature);

        await Assert.That(feature.Controllers).IsEmpty();
    }

    /// <summary>
    /// 填充测试程序集的控制器特性
    /// </summary>
    /// <returns>控制器特性</returns>
    private static ControllerFeature Populate()
    {
        var feature = new ControllerFeature();
        new FurionControllerFeatureProvider().PopulateFeature([new AssemblyPart(typeof(FurionControllerFixture).Assembly)], feature);
        return feature;
    }
}
