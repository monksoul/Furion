// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Discovery;

/// <summary>
/// 一次发现装载的撤销入口
/// </summary>
/// <remarks>
/// 装载时把句柄交给发现中枢，来源退役时经 <see cref="Release(FurionDiscoveryRetireReason)" /> 撤销装载。
/// 实现里不要长时间阻塞，否则会拖慢其他来源的退役。
/// </remarks>
internal interface IFurionDiscoveryLoadHandle
{
    /// <summary>
    /// 撤销装载
    /// </summary>
    /// <param name="reason">退役缘由</param>
    void Release(FurionDiscoveryRetireReason reason);
}
