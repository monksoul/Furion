// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting;

/// <summary>
/// 宿主服务集合的配置解析
/// </summary>
/// <remarks>
/// 取最后一个注册的 <see cref="IConfiguration" />，仅当其为直接注册的实例时返回。
/// 其余情况返回空配置，返回值不为空。
/// </remarks>
internal static class FurionHostConfiguration
{
    /// <summary>
    /// 解析宿主配置
    /// </summary>
    /// <param name="services">宿主服务集合</param>
    /// <returns>宿主配置</returns>
    internal static IConfiguration ResolveConfiguration(IServiceCollection services)
    {
        var descriptor = services.LastOrDefault(static descriptor => descriptor.ServiceType == typeof(IConfiguration));
        if (descriptor is null)
        {
            return new ConfigurationManager();
        }

        var instance = descriptor.ImplementationInstance;
        if (instance is IConfiguration configuration)
        {
            return configuration;
        }

        return new ConfigurationManager();
    }
}
