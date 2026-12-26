// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Sandbox.Models;
using System.Diagnostics;

namespace Furion.Sandbox.HostMonitoring;

/// <summary>
/// 宿主垃圾回收执行面实现
/// </summary>
/// <remarks>
/// 同一时刻只允许一次回收，重复请求直接返回空。
/// 回收阻塞当前线程直到完成。
/// </remarks>
internal sealed class FurionSandboxGarbageCollector : IFurionSandboxGarbageCollector
{
    /// <summary>
    /// 并发闸门
    /// </summary>
    private readonly SemaphoreSlim _gate;

    /// <summary>
    /// 初始化垃圾回收执行面
    /// </summary>
    public FurionSandboxGarbageCollector() : this(new SemaphoreSlim(1, 1))
    {
    }

    /// <summary>
    /// 用指定闸门初始化垃圾回收执行面
    /// </summary>
    /// <param name="gate">并发闸门</param>
    internal FurionSandboxGarbageCollector(SemaphoreSlim gate) => _gate = gate;

    /// <inheritdoc />
    public FurionSandboxGarbageCollectionRow? Collect()
    {
        if (!_gate.Wait(0))
        {
            return null;
        }

        try
        {
            var started = Stopwatch.GetTimestamp();
            var before = GC.GetTotalMemory(false);
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            var after = GC.GetTotalMemory(false);
            return new FurionSandboxGarbageCollectionRow(before, after)
            {
                DurationMilliseconds = Stopwatch.GetElapsedTime(started).TotalMilliseconds
            };
        }
        finally
        {
            _ = _gate.Release();
        }
    }
}
