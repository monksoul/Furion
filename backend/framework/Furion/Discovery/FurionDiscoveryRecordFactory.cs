// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Discovery;

/// <summary>
/// 把类型转成发现记录的工厂
/// </summary>
/// <remarks>
/// 只识别事件处理器接口 <see cref="IFurionEventHandler{T}" />。
/// 类型不实现这个接口时返回空清单。
/// </remarks>
internal static class FurionDiscoveryRecordFactory
{
    /// <summary>
    /// 读取类型实现的事件处理器接口
    /// </summary>
    /// <param name="type">候选类型</param>
    /// <returns>事件处理器接口清单</returns>
    public static IReadOnlyList<Type> GetHandlerInterfaces(Type type) =>
    [
        .. type.GetInterfaces().Where(static implemented => implemented.IsGenericType &&
                                                            implemented.GetGenericTypeDefinition() ==
                                                            typeof(IFurionEventHandler<>))
    ];

    /// <summary>
    /// 把单个类型转成发现记录
    /// </summary>
    /// <param name="type">候选类型</param>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="timestampUtc">记录时间戳</param>
    /// <returns>发现记录清单</returns>
    /// <exception cref="ArgumentNullException">类型或插件标识为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public static IReadOnlyList<FurionDiscoveryRecord> Describe(Type type, string pluginId, DateTimeOffset timestampUtc)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        var sourceAssembly = type.Assembly.GetName().Name!;
        var implementationTypeName = type.FullName!;
        var records = new List<FurionDiscoveryRecord>();

        foreach (var handlerInterface in GetHandlerInterfaces(type))
        {
            records.Add(new FurionDiscoveryRecord(pluginId, FurionDiscoveryFamilyNames.EventHandler,
                handlerInterface.GetGenericArguments()[0].FullName, implementationTypeName, sourceAssembly,
                FurionDiscoveryDeclarationKind.Interface, FurionDiscoveryStatus.Active, null, timestampUtc)
            {
                Evidence = handlerInterface.GetGenericTypeDefinition().FullName
            });
        }

        return records;
    }
}
