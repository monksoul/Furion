// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 运行配置选项校验测试
/// </summary>
/// <remarks>
/// 保存方式必须显式落在 <c>File</c> 或 <c>Memory</c>。
/// 反序列化得到的 <c>Unknown</c> 不得放行。
/// </remarks>
public sealed class FurionConfigurationOptionsTests
{
    /// <summary>
    /// 验证未知保存方式被拒绝
    /// </summary>
    [Test]
    public async Task Validate_RejectsUnknownPersistenceValue()
    {
        var options = new FurionConfigurationOptions { Persistence = FurionConfigurationPersistence.Unknown };

        var exception = (await Assert.That(() => options.Validate()).ThrowsExactly<ArgumentOutOfRangeException>())!;

        await Assert.That(exception.ParamName).IsEqualTo("Persistence");
    }

    /// <summary>
    /// 验证文件与内存保存方式不抛异常
    /// </summary>
    /// <param name="persistence">保存方式</param>
    [Test]
    [Arguments(FurionConfigurationPersistence.File)]
    [Arguments(FurionConfigurationPersistence.Memory)]
    public async Task Validate_AcceptsDefinedPersistenceValues(FurionConfigurationPersistence persistence)
    {
        var options = new FurionConfigurationOptions { Persistence = persistence };

        await Assert.That(() => options.Validate()).ThrowsNothing();
    }
}
