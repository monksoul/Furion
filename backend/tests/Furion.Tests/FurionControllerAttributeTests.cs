// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 原生控制器标记特性测试
/// </summary>
/// <remarks>
/// 覆盖控制器名的缺省与显式取值。
/// 还固定特性只能贴在类上且可继承的原生用法。
/// </remarks>
public sealed class FurionControllerAttributeTests
{
    /// <summary>
    /// 验证缺省控制器名为空
    /// </summary>
    [Test]
    public async Task Constructor_WithoutName_LeavesNameNull()
    {
        var attribute = new FurionControllerAttribute();

        await Assert.That(attribute.Name).IsNull();
    }

    /// <summary>
    /// 验证控制器名可显式指定
    /// </summary>
    [Test]
    public async Task Constructor_WithName_SetsName()
    {
        var attribute = new FurionControllerAttribute("FurionRenamedFixture");

        await Assert.That(attribute.Name).IsEqualTo("FurionRenamedFixture");
    }

    /// <summary>
    /// 验证用途限定在类声明且可继承
    /// </summary>
    [Test]
    public async Task AttributeUsage_IsClassOnlyAndInherited()
    {
        var usage = typeof(FurionControllerAttribute).GetCustomAttribute<AttributeUsageAttribute>();

        await Assert.That(usage).IsNotNull();
        await Assert.That(usage.ValidOn).IsEqualTo(AttributeTargets.Class);
        await Assert.That(usage.AllowMultiple).IsFalse();
        await Assert.That(usage.Inherited).IsTrue();
    }
}
