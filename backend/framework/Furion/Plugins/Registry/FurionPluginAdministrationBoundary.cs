// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件管理面契约的归属表
/// </summary>
/// <remarks>
/// 管理面契约只有管理控制台槽位与声明插件自身能解析。
/// </remarks>
/// <param name="logger">日志记录器，默认空时不记录告警</param>
internal sealed class FurionPluginAdministrationBoundary(ILogger<FurionPluginAdministrationBoundary>? logger = null)
{
    /// <summary>
    /// 类型全名到声明插件标识的映射
    /// </summary>
    private readonly ConcurrentDictionary<string, string> _owners = new(StringComparer.Ordinal);

    /// <summary>
    /// 登记插件的管理面契约
    /// </summary>
    /// <remarks>
    /// 同名类型重复声明时以先到者为准，后到者不覆盖。
    /// 未注册所声明服务类型的条目只告警并跳过，不占用归属表。
    /// </remarks>
    /// <param name="pluginId">声明插件标识</param>
    /// <param name="contracts">契约类型全名清单</param>
    /// <param name="providedServiceTypeNames">插件实际注册的服务类型全名清单，默认空时不做校验</param>
    /// <exception cref="ArgumentNullException">插件标识或契约清单为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public void Register(string pluginId, IReadOnlyList<string> contracts, IReadOnlyCollection<string>? providedServiceTypeNames = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(contracts);

        HashSet<string>? provided = providedServiceTypeNames is null
            ? null
            : [.. providedServiceTypeNames.Where(static name => !string.IsNullOrWhiteSpace(name))];
        foreach (var contract in contracts)
        {
            if (string.IsNullOrWhiteSpace(contract))
            {
                continue;
            }

            if (provided is not null && !provided.Contains(contract))
            {
                logger?.LogWarning(
                    "Plugin {PluginId} declares administration contract {ContractTypeName} but does not register that service; the declaration is ignored and the type stays unclaimed.",
                    pluginId,
                    contract);
                continue;
            }

            _owners.TryAdd(contract, pluginId);
        }
    }

    /// <summary>
    /// 撤销插件的管理面契约登记
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <exception cref="ArgumentNullException">插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public void Remove(string pluginId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);

        foreach (var pair in _owners)
        {
            if (string.Equals(pair.Value, pluginId, StringComparison.Ordinal))
            {
                _owners.TryRemove(pair.Key, out _);
            }
        }
    }

    /// <summary>
    /// 判断类型对消费者是否受保护
    /// </summary>
    /// <remarks>
    /// 声明者自身不受保护，其余消费者一律受保护。
    /// 未声明过的类型不受保护。
    /// </remarks>
    /// <param name="consumerPluginId">消费者插件标识，空表示宿主</param>
    /// <param name="serviceType">服务类型</param>
    /// <returns>受保护返回真</returns>
    /// <exception cref="ArgumentNullException">服务类型为空时抛出</exception>
    public bool IsProtectedFor(string? consumerPluginId, Type serviceType)
    {
        ArgumentNullException.ThrowIfNull(serviceType);

        var name = serviceType.FullName;
        if (string.IsNullOrEmpty(name) || !_owners.TryGetValue(name, out var owner))
        {
            return false;
        }

        return !string.Equals(owner, consumerPluginId, StringComparison.Ordinal);
    }

    /// <summary>
    /// 已登记的管理面契约数量
    /// </summary>
    public int Count => _owners.Count;
}
