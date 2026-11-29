// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Runtime;

/// <summary>
/// 插件运行时的缓存驱逐决策
/// </summary>
/// <remarks>
/// 驱逐不完整时仍请求卸载，插件标记为待重启。
/// </remarks>
internal sealed partial class FurionPluginRuntimeHost
{
    /// <summary>
    /// 判断缓存驱逐不完整时是否仍请求卸载
    /// </summary>
    /// <remarks>
    /// 停用阶段也请求卸载。
    /// </remarks>
    /// <param name="cacheEvictionIncomplete">缓存驱逐是否有后台锚点未结束</param>
    /// <returns>需要请求卸载返回真</returns>
    internal static bool ShouldUnloadAfterIncompleteEviction(bool cacheEvictionIncomplete)
    {
        _ = cacheEvictionIncomplete;
        return true;
    }
}
