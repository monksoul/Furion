// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Runtime;

/// <summary>
/// 插件接口面重建策略
/// </summary>
/// <remarks>
/// 停用只让缓存失效，接口文档下次请求时按需重建。
/// 卸载与动态产物退役立刻重建，缓存不持有已卸载插件类型。
/// </remarks>
internal static class FurionApiSurfaceRefreshPolicy
{
    /// <summary>
    /// 判断本次退役是否需要立刻重建接口面
    /// </summary>
    /// <param name="reason">退役缘由</param>
    /// <returns>需要立刻重建时返回真</returns>
    internal static bool NeedsEagerRebuild(FurionDiscoveryRetireReason reason) =>
        reason is not FurionDiscoveryRetireReason.Disabled;
}
