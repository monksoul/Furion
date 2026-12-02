// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 可空数组型选项与模块特性的冻结测试
/// </summary>
/// <remarks>
/// 非空赋值时复制，调用方改动原数组不影响已复制的值。
/// 空赋值保留空语义，由各自校验点决定拒绝还是按空处理。
/// </remarks>
public sealed class FurionModuleAttributeContractTests
{
    /// <summary>
    /// 验证模块依赖数组复制后调用方改动不影响已复制值且空语义保持
    /// </summary>
    [Test]
    public async Task DependencyArrays_AreCopiedAndNullSemanticsKept()
    {
        var after = new[] { typeof(string) };
        var attribute = new FurionModuleAttribute { After = after, Before = null };

        after[0] = typeof(int);

        await Assert.That(attribute.After).HasSingleItem();
        await Assert.That(attribute.After![0]).IsEqualTo(typeof(string));
        await Assert.That(attribute.Before).IsNull();
    }

    /// <summary>
    /// 验证选项数组复制后调用方改动不影响已复制值且空赋值被校验拒绝
    /// </summary>
    [Test]
    public async Task OptionArrays_AreCopiedAndNullRejectedByValidation()
    {
        var prefixes = new[] { "first" };
        var observability = new FurionObservabilityOptions { LogCaptureCategoryPrefixes = prefixes };
        prefixes[0] = "second";

        var assemblies = new List<string> { "First.Assembly" };
        var modules = new FurionModuleOptions { Assemblies = assemblies };
        assemblies[0] = "Second.Assembly";
        var empty = new FurionModuleOptions { Assemblies = null! };

        await Assert.That(observability.LogCaptureCategoryPrefixes[0]).IsEqualTo("first");
        await Assert.That(modules.Assemblies[0]).IsEqualTo("First.Assembly");
        await Assert.That(() => empty.Validate()).ThrowsExactly<ArgumentNullException>();
    }
}
