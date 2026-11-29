// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry.Events;

/// <summary>
/// 能力提供者被覆盖事件
/// </summary>
/// <remarks>
/// 同一契约的生效登记被新登记覆盖后发布。
/// 事件归属原提供者插件。
/// </remarks>
/// <param name="pluginId">被覆盖登记的原提供者插件标识</param>
/// <param name="contractTypeName">契约类型全名</param>
/// <param name="previousProvider">原提供者插件标识</param>
/// <param name="currentProvider">现提供者插件标识</param>
public sealed class FurionRegistrationSupersededEvent(
    string pluginId,
    string contractTypeName,
    string previousProvider,
    string currentProvider) : FurionPluginEvent(pluginId)
{
    /// <summary>
    /// 契约类型全名
    /// </summary>
    public string ContractTypeName { get; init; } = contractTypeName;

    /// <summary>
    /// 原提供者插件标识
    /// </summary>
    public string PreviousProvider { get; init; } = previousProvider;

    /// <summary>
    /// 现提供者插件标识
    /// </summary>
    public string CurrentProvider { get; init; } = currentProvider;
}
