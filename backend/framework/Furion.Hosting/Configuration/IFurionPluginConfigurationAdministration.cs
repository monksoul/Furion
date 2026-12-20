// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Configuration;

/// <summary>
/// 插件配置节的 JSON 文档管理面契约
/// </summary>
/// <remarks>
/// 读写范围固定是 <c>Furion:Plugins:{插件标识}</c>，不能写到别的节。
/// 写入整节替换一次并触发一次重载，插件立刻读到新值。
/// 仅受信任的管理类插件使用。
/// </remarks>
public interface IFurionPluginConfigurationAdministration
{
    /// <summary>
    /// 运行时配置是否可用
    /// </summary>
    /// <remarks>
    /// 宿主没有挂载运行时配置源时为假。
    /// 为假时写入抛错误码为 <c>configuration.unavailable</c> 的异常。
    /// </remarks>
    bool IsAvailable { get; }

    /// <summary>
    /// 当前写入的保存方式
    /// </summary>
    /// <remarks>
    /// 保存到文件时写入落盘，重启后自动恢复。
    /// 只留在内存时进程退出就丢失。
    /// </remarks>
    FurionConfigurationPersistence Persistence { get; }

    /// <summary>
    /// 读取插件配置节
    /// </summary>
    /// <remarks>
    /// 读到的值是插件实际读到的最终值，多个来源时取优先级最高的那个。
    /// 插件配置节不存在时返回空对象。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>插件配置节的 JSON 文档</returns>
    /// <exception cref="ArgumentNullException">插件标识为 null 时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    Task<FurionPluginConfigurationDocument> ReadAsync(string pluginId, CancellationToken cancellationToken = default);

    /// <summary>
    /// 用一份 JSON 对象整体替换插件配置节
    /// </summary>
    /// <remarks>
    /// 文档里没有的键从运行时配置里删掉。
    /// 值为空的键保留现有值，机密键原样写回不会丢值。
    /// 只改运行时配置层，配置文件里的键不受影响。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="json">配置节的 JSON 对象文本</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>实际改动的键数量</returns>
    /// <exception cref="ArgumentNullException">插件标识或文档为 null 时抛出</exception>
    /// <exception cref="ArgumentException">插件标识或文档为空或只含空白时抛出</exception>
    /// <exception cref="FurionConfigurationException">文档不是合法 JSON 对象、键非法、命中受保护键或运行时配置源未挂载时抛出</exception>
    Task<int> WriteAsync(string pluginId, string json, CancellationToken cancellationToken = default);
}
