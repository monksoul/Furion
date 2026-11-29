// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Configuration.CommandLine;
using Microsoft.Extensions.Configuration.EnvironmentVariables;

namespace Furion.Configuration;

/// <summary>
/// 运行时配置的扩展方法
/// </summary>
/// <remarks>
/// 把可读写的运行时配置源挂到宿主配置上。
/// </remarks>
public static class FurionConfigurationExtensions
{
    /// <summary>
    /// 挂载运行时配置源
    /// </summary>
    /// <remarks>
    /// 注册运行时可写配置源，重复注册以第一次为准。
    /// 配置优先级从高到低为命令行、环境变量、运行时配置、用户机密、配置文件、默认值。
    /// <c>AddFurion</c> 默认已注册，无需手动调用。
    /// </remarks>
    /// <param name="builder">宿主配置构建器</param>
    /// <param name="options">运行时设置选项，默认空</param>
    /// <returns>宿主配置构建器，支持链式调用</returns>
    /// <exception cref="ArgumentNullException">配置构建器为空时抛出</exception>
    public static IConfigurationBuilder AddFurionConfiguration(this IConfigurationBuilder builder, FurionConfigurationOptions? options = null)
    {
        ArgumentNullException.ThrowIfNull(builder);
        if (builder.Sources.OfType<FurionConfigurationSource>().Any())
        {
            return builder;
        }

        var source = new FurionConfigurationSource(options);
        var index = ResolveInsertIndex(builder.Sources);
        if (index == builder.Sources.Count)
        {
            builder.Sources.Add(source);
        }
        else
        {
            builder.Sources.Insert(index, source);
        }

        return builder;
    }

    /// <summary>
    /// 解析运行时配置提供程序
    /// </summary>
    /// <param name="configuration">宿主配置</param>
    /// <returns>运行时配置提供程序，未挂载时为空</returns>
    /// <exception cref="ArgumentNullException">宿主配置为空时抛出</exception>
    internal static FurionConfigurationProvider? GetFurionConfiguration(this IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        return configuration is IConfigurationRoot root ? root.Providers.OfType<FurionConfigurationProvider>().FirstOrDefault() : null;
    }

    /// <summary>
    /// 解析插入位次
    /// </summary>
    /// <param name="sources">配置源清单</param>
    /// <returns>插入位次，等于清单长度时追加</returns>
    private static int ResolveInsertIndex(IList<IConfigurationSource> sources)
    {
        for (var index = 0; index < sources.Count; index++)
        {
            if (sources[index] is EnvironmentVariablesConfigurationSource or CommandLineConfigurationSource)
            {
                return index;
            }
        }

        return sources.Count;
    }
}
