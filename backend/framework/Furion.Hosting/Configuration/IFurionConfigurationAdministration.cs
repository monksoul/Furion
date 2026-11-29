// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Configuration;

/// <summary>
/// 全局运行时配置的管理面契约
/// </summary>
/// <remarks>
/// 插件自身的 <see cref="IFurionConfigurationWriter"/> 只能写本插件区段，本接口管根节下的全部配置。
/// 机密键的值统一为空，只返回是否已配置。
/// 仅受信任的管理类插件使用，例如 <c>furion-sandbox</c> 的设置控制器。
/// </remarks>
public interface IFurionConfigurationAdministration
{
    /// <summary>
    /// 全局运行时配置是否可用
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
    /// 列出配置里的叶子键
    /// </summary>
    /// <param name="section">节路径，传空表示全部配置</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>配置项清单，机密键值为空</returns>
    /// <exception cref="FurionConfigurationException">节路径非法时抛出</exception>
    Task<IReadOnlyList<FurionConfigurationEntry>> InspectAsync(string? section = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// 写入一个全局配置项
    /// </summary>
    /// <param name="key">配置键全路径</param>
    /// <param name="value">配置值，传空表示删掉这个键</param>
    /// <param name="isSecret">是否把这一项标成机密，默认假</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写入是否改变了配置，未改变时为假</returns>
    /// <exception cref="ArgumentNullException">键为 null 时抛出</exception>
    /// <exception cref="ArgumentException">键为空或只含空白时抛出</exception>
    /// <exception cref="FurionConfigurationException">键格式非法时抛出</exception>
    /// <exception cref="FurionConfigurationException">命中受保护键时抛出</exception>
    /// <exception cref="FurionConfigurationException">运行时配置源未挂载时抛出</exception>
    Task<bool> SetAsync(string key, string? value, bool isSecret = false, CancellationToken cancellationToken = default);
}
