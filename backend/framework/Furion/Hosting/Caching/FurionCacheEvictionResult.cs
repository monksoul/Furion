// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting.Caching;

/// <summary>
/// 一次锚点释放的统计结果
/// </summary>
/// <remarks>
/// 失败锚点数大于零表示缓存可能仍引用插件类型，程序集可能无法回收。
/// </remarks>
/// <param name="SucceededAnchors">释放成功的锚点数</param>
/// <param name="FailedAnchors">释放失败、超时或预算耗尽没执行的锚点数</param>
/// <param name="SkippedAnchors">因规则停用而没执行的锚点数，默认 0</param>
/// <param name="Incomplete">是否有超时锚点的后台释放仍未结束，默认假</param>
internal readonly record struct FurionCacheEvictionResult(int SucceededAnchors, int FailedAnchors, int SkippedAnchors = 0, bool Incomplete = false)
{
    /// <summary>
    /// 是否存在释放失败的锚点
    /// </summary>
    public bool HasFailures => FailedAnchors > 0;

    /// <summary>
    /// 是否存在被规则停用的锚点
    /// </summary>
    public bool HasSkipped => SkippedAnchors > 0;

    /// <summary>
    /// 是否有超时锚点的后台释放仍未结束
    /// </summary>
    /// <remarks>
    /// 这种锚点仍在后台运行，装载上下文可能暂时无法回收。
    /// </remarks>
    public bool HasIncomplete => Incomplete;
}
