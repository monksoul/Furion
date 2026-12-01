// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Runtime.CompilerServices;

namespace Furion.Tests;

/// <summary>
/// 可反复触发的变更令牌源测试
/// </summary>
/// <remarks>
/// 旧令牌取消并释放后仍可注册回调，释放令牌源不触发变更回调。
/// </remarks>
public sealed class FurionRefreshableChangeTokenTests
{
    /// <summary>
    /// 验证触发变更后旧令牌仍可安全注册回调并立即回调
    /// </summary>
    [Test]
    public async Task Notify_KeepsPreviousTokenRegistrable()
    {
        using var source = new FurionRefreshableChangeToken();
        var token = source.GetChangeToken();
        source.Notify();

        var state = new StrongBox<bool>(false);
        using var registration = token.RegisterChangeCallback(static value => ((StrongBox<bool>)value!).Value = true, state);
        await Assert.That(token.HasChanged).IsTrue();
        await Assert.That(state.Value).IsTrue();
    }

    /// <summary>
    /// 验证触发变更后取消并释放上一令牌源
    /// </summary>
    [Test]
    public async Task Notify_DisposesPreviousSource()
    {
        using var source = new FurionRefreshableChangeToken();
        var previous = ReadSource(source);

        source.Notify();

        var current = ReadSource(source);
        await Assert.That(previous.IsCancellationRequested).IsTrue();
        await Assert.That(() => { _ = previous.Token; }).ThrowsExactly<ObjectDisposedException>();
        await Assert.That(current).IsNotSameReferenceAs(previous);
    }

    /// <summary>
    /// 验证释放后上一令牌源被释放
    /// </summary>
    [Test]
    public async Task Dispose_ReleasesPreviousSource()
    {
        var source = new FurionRefreshableChangeToken();
        var previous = ReadSource(source);
        var token = source.GetChangeToken();
        source.Dispose();

        await Assert.That(token.HasChanged).IsFalse();
        await Assert.That(() => { _ = previous.Token; }).ThrowsExactly<ObjectDisposedException>();
        using var registration = token.RegisterChangeCallback(static _ => { }, null);
        await Assert.That(source.GetChangeToken().HasChanged).IsFalse();
    }

    /// <summary>
    /// 验证释放后已发出的令牌仍可注册回调且不触发变更
    /// </summary>
    [Test]
    public async Task Dispose_DoesNotInvalidatePreviouslyIssuedToken()
    {
        var source = new FurionRefreshableChangeToken();
        var token = source.GetChangeToken();
        source.Dispose();

        await Assert.That(token.HasChanged).IsFalse();
        using var registration = token.RegisterChangeCallback(static _ => { }, null);
        await Assert.That(token.HasChanged).IsFalse();
    }

    /// <summary>
    /// 验证释放后取到的令牌永不触发
    /// </summary>
    [Test]
    public async Task Dispose_ReturnsNeverChangingToken()
    {
        var source = new FurionRefreshableChangeToken();
        source.Dispose();
        source.Notify();

        await Assert.That(source.GetChangeToken().HasChanged).IsFalse();
    }

    /// <summary>
    /// 读取当前令牌源实例
    /// </summary>
    /// <param name="source">可反复触发的变更令牌源</param>
    /// <returns>当前令牌源</returns>
    private static CancellationTokenSource ReadSource(FurionRefreshableChangeToken source)
        => (CancellationTokenSource)typeof(FurionRefreshableChangeToken)
            .GetField("_source", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(source)!;
}
