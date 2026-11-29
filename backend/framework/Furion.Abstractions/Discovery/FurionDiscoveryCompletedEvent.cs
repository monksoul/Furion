// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Discovery;

/// <summary>
/// 一个插件完成发现装配后发布的事件
/// </summary>
/// <remarks>
/// 按成功与失败的数量判断这次装配是否正常。
/// </remarks>
/// <param name="PluginId">插件标识，表示这次装配属于哪个插件</param>
/// <param name="Scanned">扫描到的类型数</param>
/// <param name="Wired">装配成功的条数</param>
/// <param name="Failed">装配失败的条数</param>
/// <param name="Elapsed">装配耗时</param>
public sealed record FurionDiscoveryCompletedEvent(string PluginId, int Scanned, int Wired, int Failed, TimeSpan Elapsed) : IFurionHostOnlyEvent;
