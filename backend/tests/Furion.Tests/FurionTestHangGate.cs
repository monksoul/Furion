// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Collections.Concurrent;

namespace Furion.Tests;

/// <summary>
/// 测试用的挂起门，跨程序集装载容器共享
/// </summary>
/// <remarks>
/// 让动态编译的插件代码停在门处，用来验证装载限时是否放弃。
/// 门按名称复用，先复位再让插件进入，结束时必须放行。
/// </remarks>
public static class FurionTestHangGate
{
    /// <summary>
    /// 按名称复用的手动复位门
    /// </summary>
    private static readonly ConcurrentDictionary<string, ManualResetEventSlim> s_gates = new(StringComparer.Ordinal);

    /// <summary>
    /// 取得指定名称的门并复位为未放行
    /// </summary>
    /// <param name="name">门名称，默认值为 <c>gate</c></param>
    public static void Reset(string name = "gate") => Gate(name).Reset();

    /// <summary>
    /// 阻塞当前线程，直到门放行或等待超时
    /// </summary>
    /// <remarks>
    /// 等待上限固定 30 秒，超时直接抛异常判定测试失败。
    /// </remarks>
    /// <param name="name">门名称，默认值为 <c>gate</c></param>
    /// <exception cref="TimeoutException">等待超过上限仍未放行时抛出</exception>
    public static void Wait(string name = "gate")
    {
        if (!Gate(name).Wait(s_hangWaitTimeout))
        {
            throw new TimeoutException($"Test hang gate '{name}' was not released within {s_hangWaitTimeout}.");
        }
    }

    /// <summary>
    /// 挂起门限时等待上限
    /// </summary>
    /// <remarks>
    /// 固定 30 秒，插件线程漏放行时最迟 30 秒自行解除阻塞。
    /// </remarks>
    private static readonly TimeSpan s_hangWaitTimeout = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 放行在指定名称上阻塞的线程
    /// </summary>
    /// <param name="name">门名称，默认值为 <c>gate</c></param>
    public static void Release(string name = "gate") => Gate(name).Set();

    /// <summary>
    /// 放行并移除指定名称的门
    /// </summary>
    /// <remarks>
    /// 先放行再移除，晚到的等待线程不会永久阻塞。
    /// 不释放门对象，晚到的等待线程可能可能仍持有，交给 GC 回收。
    /// </remarks>
    /// <param name="name">门名称，默认值为 <c>gate</c></param>
    public static void Remove(string name = "gate")
    {
        if (s_gates.TryRemove(name, out var gate))
        {
            gate.Set();
        }
    }

    /// <summary>
    /// 取得或创建指定名称的门
    /// </summary>
    /// <param name="name">门名称</param>
    /// <returns>手动复位门</returns>
    private static ManualResetEventSlim Gate(string name) => s_gates.GetOrAdd(name, static _ => new ManualResetEventSlim(false));
}
