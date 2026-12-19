// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Modules;

/// <summary>
/// 把宿主服务集合整理成服务注册记录
/// </summary>
/// <remarks>
/// 同一服务类型多次注册时取最后一次的注册信息。
/// 不属于任何模块注册项集合的注册归为平台来源。
/// </remarks>
internal static class FurionServiceLedger
{
    /// <summary>
    /// 生成服务注册记录
    /// </summary>
    /// <param name="services">宿主服务集合</param>
    /// <param name="ranges">模块注册项集合</param>
    /// <returns>按服务类型聚合的注册记录</returns>
    /// <exception cref="ArgumentNullException">服务集合或注册项集合为空时抛出</exception>
    public static IReadOnlyList<FurionServiceRegistration> Project(IServiceCollection services, IReadOnlyList<FurionModuleRegistrationRange> ranges)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(ranges);
        var sources = new Dictionary<ServiceDescriptor, FurionModuleSource>(ReferenceEqualityComparer.Instance);
        foreach (var range in ranges)
        {
            foreach (var descriptor in range.Descriptors)
            {
                sources.TryAdd(descriptor, range.Source);
            }
        }

        var entries = new List<FurionServiceRegistration>();
        var positions = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var descriptor in services)
        {
            var source = sources.GetValueOrDefault(descriptor, FurionModuleSource.Platform);
            var serviceTypeName = descriptor.ServiceType.FullName!;
            var serviceAssemblyName = descriptor.ServiceType.Assembly.GetName().Name ?? string.Empty;
            if (positions.TryGetValue(serviceTypeName, out var position))
            {
                var existing = entries[position];
                entries[position] = new FurionServiceRegistration(existing.ServiceTypeName, descriptor.ImplementationType?.FullName, descriptor.Lifetime, source, existing.Count + 1, serviceAssemblyName);
            }
            else
            {
                positions[serviceTypeName] = entries.Count;
                entries.Add(new FurionServiceRegistration(serviceTypeName, descriptor.ImplementationType?.FullName, descriptor.Lifetime, source, 1, serviceAssemblyName));
            }
        }

        return entries;
    }
}
