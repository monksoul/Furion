// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Residue;

/// <summary>
/// 残留探针的装载上下文归属判定
/// </summary>
/// <remarks>
/// 返回的谓词持有装载上下文强引用，只在本次检查内使用，不得长期保存。
/// </remarks>
internal static class FurionPluginResidueAttribution
{
    /// <summary>
    /// 生成程序集归属谓词
    /// </summary>
    /// <remarks>
    /// 弱引用为空时返回空，不区分新旧副本。
    /// 弱引用已回收时返回恒为假的谓词。
    /// </remarks>
    /// <param name="unloadedContext">已卸载装载上下文弱引用，可为空</param>
    /// <returns>归属谓词，空表示不区分新旧副本</returns>
    internal static Func<Assembly, bool>? BelongsTo(WeakReference<AssemblyLoadContext>? unloadedContext)
    {
        if (unloadedContext is null)
        {
            return null;
        }

        return unloadedContext.TryGetTarget(out var context)
            ? assembly => AssemblyLoadContext.GetLoadContext(assembly) == context
            : static _ => false;
    }
}
