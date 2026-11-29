// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry.Events;

/// <summary>
/// 插件已卸载事件
/// </summary>
/// <remarks>
/// 插件卸载后发布。
/// 事件负载不持有程序集引用。
/// </remarks>
public sealed class FurionPluginUninstalledEvent : FurionPluginEvent
{
    /// <summary>
    /// 初始化插件已卸载事件
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">卸载的版本</param>
    /// <param name="removeData">是否同时抹除插件数据文件</param>
    /// <param name="assemblyName">被卸载插件的程序集简单名，默认空表示未知</param>
    /// <param name="assemblyVersion">被卸载插件的程序集版本，默认空表示未知</param>
    public FurionPluginUninstalledEvent(string pluginId, string version, bool removeData, string? assemblyName = null, string? assemblyVersion = null) : base(pluginId)
    {
        Version = version;
        RemoveData = removeData;
        AssemblyName = assemblyName;
        AssemblyVersion = assemblyVersion;
    }

    /// <summary>
    /// 卸载版本
    /// </summary>
    public string Version { get; init; }

    /// <summary>
    /// 是否同时抹除插件数据文件
    /// </summary>
    public bool RemoveData { get; init; }

    /// <summary>
    /// 被卸载插件的程序集简单名
    /// </summary>
    /// <remarks>
    /// 可用它清理按程序集名键控的静态缓存。
    /// </remarks>
    public string? AssemblyName { get; init; }

    /// <summary>
    /// 被卸载插件的程序集版本
    /// </summary>
    public string? AssemblyVersion { get; init; }
}
