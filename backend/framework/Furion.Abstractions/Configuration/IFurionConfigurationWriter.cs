// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Configuration;

/// <summary>
/// 写入运行时配置的契约
/// </summary>
/// <remarks>
/// 只写当前插件的配置节，新值立刻生效并通知订阅方。
/// 默认保存到文件，重启后恢复，保存方式设为内存时只改内存。
/// 写入面不做强制拦截，进程内插件仍可直接改根配置。
/// </remarks>
public interface IFurionConfigurationWriter
{
    /// <summary>
    /// 调用方插件标识
    /// </summary>
    string PluginId { get; }

    /// <summary>
    /// 运行时配置写入是否可用
    /// </summary>
    /// <remarks>
    /// 宿主没有挂载设置配置源时为假。
    /// 为假时所有写入方法都抛错误码为 <c>configuration.unavailable</c> 的异常。
    /// </remarks>
    bool IsAvailable { get; }

    /// <summary>
    /// 写入一个配置项
    /// </summary>
    /// <remarks>
    /// 值或机密标记没有变化时不记变更，也不通知订阅方。
    /// </remarks>
    /// <param name="key">配置键，相对当前插件的配置节</param>
    /// <param name="value">配置值，传空表示删掉这个键</param>
    /// <param name="isSecret">是否标记为机密，默认假</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>写入是否改变了配置，未改变时为假</returns>
    /// <exception cref="ArgumentException">配置键为空或只含空白时抛出</exception>
    /// <exception cref="FurionConfigurationException">配置键非法、命中受保护键或配置源未挂载时抛出</exception>
    Task<bool> SetAsync(string key, string? value, bool isSecret = false, CancellationToken cancellationToken = default);

    /// <summary>
    /// 删掉一个配置项
    /// </summary>
    /// <param name="key">配置键，相对当前插件的配置节</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>删除是否改变了配置，键不存在时为假</returns>
    /// <exception cref="ArgumentException">配置键为空或只含空白时抛出</exception>
    /// <exception cref="FurionConfigurationException">配置键非法、命中受保护键或配置源未挂载时抛出</exception>
    Task<bool> RemoveAsync(string key, CancellationToken cancellationToken = default);

    /// <summary>
    /// 删掉整个配置节
    /// </summary>
    /// <param name="section">节路径，相对当前插件的配置节，默认空表示插件节本身</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>实际删掉的键数量</returns>
    /// <exception cref="ArgumentException">节路径为空白时抛出</exception>
    /// <exception cref="FurionConfigurationException">节路径非法、命中受保护键或配置源未挂载时抛出</exception>
    Task<int> RemoveSectionAsync(string? section = null, CancellationToken cancellationToken = default);

    /// <summary>
    /// 用一份键值整体替换一个配置节
    /// </summary>
    /// <remarks>
    /// 节里的内容换成给定键值，只替换一次并通知一次。
    /// </remarks>
    /// <param name="section">节路径，相对当前插件的配置节，默认空表示插件节本身</param>
    /// <param name="values">节里的相对键值，值为空表示不写这个键</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>实际改动的键数量</returns>
    /// <exception cref="ArgumentNullException">键值集合为空时抛出</exception>
    /// <exception cref="ArgumentException">节路径或相对键为空白时抛出</exception>
    /// <exception cref="FurionConfigurationException">节路径或相对键非法、命中受保护键或配置源未挂载时抛出</exception>
    Task<int> ReplaceSectionAsync(string? section, IReadOnlyDictionary<string, string?> values, CancellationToken cancellationToken = default);

    /// <summary>
    /// 替换配置节并声明其中的机密键
    /// </summary>
    /// <remarks>
    /// 列在机密键集合里的相对键即使不符合机密键命名规则也按机密落盘，重启后仍可解密读回。
    /// 实现必须整节一次替换并在同一次落盘里写入机密标记，不得先写明文再补标记。
    /// </remarks>
    /// <param name="section">节路径，相对当前插件的配置节，默认空表示插件节本身</param>
    /// <param name="values">节里的相对键值，值为空表示不写这个键</param>
    /// <param name="secretKeys">节内需要按机密落盘的相对键，不能为空集合</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>实际改动的键数量</returns>
    /// <exception cref="ArgumentNullException">键值集合或机密键集合为 null 时抛出</exception>
    /// <exception cref="ArgumentException">机密键集合为空或节路径为空白时抛出</exception>
    /// <exception cref="NotSupportedException">实现未覆盖本方法时抛出</exception>
    /// <exception cref="FurionConfigurationException">节路径或相对键非法、命中受保护键或配置源未挂载时抛出</exception>
    Task<int> ReplaceSectionWithSecretsAsync(string? section, IReadOnlyDictionary<string, string?> values, IReadOnlyCollection<string> secretKeys, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException("The configuration writer implementation must replace the section and persist secret markers in one write; implement ReplaceSectionWithSecretsAsync instead of relying on a plaintext intermediate write.");
}
