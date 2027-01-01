// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using Furion.Web.Responses;

namespace Furion.Tests;

/// <summary>
/// 插件依赖异常工厂方法的单元测试
/// </summary>
/// <remarks>
/// 逐个检查错误码、依赖链和消息是否符合预期。
/// 依赖清单为空或环路少于两个节点时要求抛出参数异常。
/// </remarks>
public sealed class FurionPluginDependencyExceptionTests
{
    /// <summary>
    /// 验证依赖缺失异常的错误码、依赖链与消息
    /// </summary>
    [Test]
    public async Task Missing_SetsCodeChainAndMessage()
    {
        var exception = FurionPluginDependencyException.Missing("a", ["b>=1.0", "c"]);

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.missing");
        await Assert.That(exception.Chain).IsEquivalentTo(["b>=1.0", "c"], CollectionOrdering.Matching);
        await Assert.That(exception.Message).Contains("b>=1.0");
        await Assert.That(exception.Message).Contains("c");
    }

    /// <summary>
    /// 验证依赖缺失清单为空时抛出参数异常
    /// </summary>
    [Test]
    public async Task Missing_NullList_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => FurionPluginDependencyException.Missing("a", null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("dependencies");
    }

    /// <summary>
    /// 验证依赖被禁用异常的错误码、依赖链与消息
    /// </summary>
    [Test]
    public async Task Disabled_SetsCodeChainAndMessage()
    {
        var exception = FurionPluginDependencyException.Disabled("a", ["b", "c"]);

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.disabled");
        await Assert.That(exception.Chain).IsEquivalentTo(["b", "c"], CollectionOrdering.Matching);
        await Assert.That(exception.Message).Contains("b");
    }

    /// <summary>
    /// 验证被禁用清单为空时抛出参数异常
    /// </summary>
    [Test]
    public async Task Disabled_NullList_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => FurionPluginDependencyException.Disabled("a", null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("dependencies");
    }

    /// <summary>
    /// 验证循环依赖异常的错误码、依赖链与消息
    /// </summary>
    [Test]
    public async Task Cycle_SetsCodeChainAndMessage()
    {
        var exception = FurionPluginDependencyException.Cycle(["a", "b", "a"]);

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.cycle");
        await Assert.That(exception.Chain).IsEquivalentTo(["a", "b", "a"], CollectionOrdering.Matching);
        await Assert.That(exception.Message).Contains("a");
        await Assert.That(exception.Message).Contains("b");
    }

    /// <summary>
    /// 验证环路少于两个节点时抛出参数异常
    /// </summary>
    [Test]
    public async Task Cycle_SingleElement_ThrowsArgumentException()
    {
        var exception = (await Assert.That(() => FurionPluginDependencyException.Cycle(["a"])).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("cycle");
    }

    /// <summary>
    /// 验证环路为空时抛出参数异常
    /// </summary>
    [Test]
    public async Task Cycle_Null_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => FurionPluginDependencyException.Cycle(null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("cycle");
    }

    /// <summary>
    /// 验证依赖自身异常的错误码、依赖链与消息
    /// </summary>
    [Test]
    public async Task Self_SetsCodeChainAndMessage()
    {
        var exception = FurionPluginDependencyException.Self("a");

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.self");
        await Assert.That(exception.Chain).IsEquivalentTo(["a"], CollectionOrdering.Matching);
        await Assert.That(exception.Message).Contains("a");
    }

    /// <summary>
    /// 验证版本冲突异常的错误码、依赖链与消息
    /// </summary>
    [Test]
    public async Task VersionMismatch_SetsCodeChainAndMessage()
    {
        var exception = FurionPluginDependencyException.VersionMismatch("a", "b>=2.0.0", "2.0.0", "1.0.0");

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.version_mismatch");
        await Assert.That(exception.Chain).IsEquivalentTo(["b>=2.0.0"], CollectionOrdering.Matching);
        await Assert.That(exception.Message).Contains("2.0.0");
        await Assert.That(exception.Message).Contains("1.0.0");
    }

    /// <summary>
    /// 验证反向依赖阻止异常的错误码、依赖链、消息与冲突细节
    /// </summary>
    [Test]
    public async Task BlockedBy_SetsCodeChainAndMessage()
    {
        var exception = FurionPluginDependencyException.BlockedBy("b", ["a", "c"]);

        await Assert.That(exception.Code).IsEqualTo("plugin.dependency.blocked_by");
        await Assert.That(exception.Chain).IsEquivalentTo(["a", "c"], CollectionOrdering.Matching);
        await Assert.That(exception.Message).Contains("a");
        await Assert.That(exception.Message).Contains("b");
        var denial = (await Assert.That(exception.Details).IsTypeOf<FurionResourceDenial>())!;
        await Assert.That(denial.StatusCode).IsEqualTo(409);
        await Assert.That(denial.Field).IsEqualTo("dependents");
    }

    /// <summary>
    /// 验证反向依赖清单为空时抛出参数异常
    /// </summary>
    [Test]
    public async Task BlockedBy_Null_ThrowsArgumentNullException()
    {
        var exception = (await Assert.That(() => FurionPluginDependencyException.BlockedBy("b", null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("dependents");
    }
}
