// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.PlatformModules;

namespace Furion.Tests;

/// <summary>
/// 一次请求只包装一次插件作用域的标记测试
/// </summary>
/// <remarks>
/// 中间件重复进入时第二次起不再建插件作用域，同一请求内不会出现两个插件作用域。
/// </remarks>
public sealed class FurionPluginScopeMarkerTests
{
    /// <summary>
    /// 验证同一请求只有第一次占用成功
    /// </summary>
    [Test]
    public async Task TryBegin_SecondCallInSameRequest_ReturnsFalse()
    {
        var context = new DefaultHttpContext();

        await Assert.That(FurionPluginScopeMarker.TryBegin(context)).IsTrue();
        await Assert.That(FurionPluginScopeMarker.TryBegin(context)).IsFalse();
    }

    /// <summary>
    /// 验证不同请求各自独立占用
    /// </summary>
    [Test]
    public async Task TryBegin_AnotherRequest_IsIndependent()
    {
        var first = new DefaultHttpContext();
        var second = new DefaultHttpContext();

        await Assert.That(FurionPluginScopeMarker.TryBegin(first)).IsTrue();
        await Assert.That(FurionPluginScopeMarker.TryBegin(second)).IsTrue();
    }

    /// <summary>
    /// 验证上下文为空时抛出
    /// </summary>
    [Test]
    public async Task TryBegin_NullContext_Throws()
    {
        var exception = (await Assert.That(() => FurionPluginScopeMarker.TryBegin(null!)).ThrowsExactly<ArgumentNullException>())!;

        await Assert.That(exception.ParamName).IsEqualTo("context");
    }
}
