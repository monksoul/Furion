// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 判断插件装载上下文是否已回收
/// </summary>
internal static class FurionPluginLoadContextProbe
{
    /// <summary>
    /// 判断装载上下文是否仍存活
    /// </summary>
    /// <param name="reference">装载上下文弱引用，为空表示无装载上下文</param>
    /// <returns>仍能取到目标返回真</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool IsAlive(WeakReference<AssemblyLoadContext>? reference) =>
        reference is not null && reference.TryGetTarget(out _);
}
