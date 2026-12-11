// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 装载上下文卸载等待的测试
/// </summary>
/// <remarks>
/// 超时必须抛错，不能只打印诊断让调用方误以为已回收。
/// </remarks>
public sealed class FurionWaitForUnloadTests
{
    /// <summary>
    /// 静态根引用的对象，保证弱引用始终存活
    /// </summary>
    private static readonly object s_rooted = new();

    /// <summary>
    /// 验证等待超时时抛出异常而不是静默返回
    /// </summary>
    [Test]
    public async Task WaitForUnload_Timeout_Throws()
    {
        var reference = new WeakReference(s_rooted);
        var thrown = false;
        try
        {
            await TestHelpers.WaitForUnloadAsync(reference, TimeSpan.FromMilliseconds(100));
        }
        catch (InvalidOperationException)
        {
            thrown = true;
        }

        await Assert.That(thrown).IsTrue()
            .Because("a timed out unload wait must fail the test instead of reporting success");
        await Assert.That(reference.IsAlive).IsTrue();
    }
}
