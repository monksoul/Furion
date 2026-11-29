// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Discovery;

/// <summary>
/// 查询发现记录时使用的过滤条件
/// </summary>
/// <remarks>
/// 简单名是程序集文件名去掉目录和扩展名，发现族是记录的分组名。
/// 过滤条件为空表示不过滤。
/// 填写多个条件时全部满足才命中。
/// </remarks>
public sealed class FurionDiscoveryQuery
{
    /// <summary>
    /// 初始化发现记录查询
    /// </summary>
    /// <param name="pluginId">插件标识过滤，默认空表示不限插件</param>
    /// <param name="family">发现族名过滤，默认空表示不限发现族</param>
    /// <param name="assemblyName">来源程序集简单名过滤，默认空表示不限程序集</param>
    /// <param name="typeName">实现类型全名过滤，默认空表示不限类型</param>
    /// <param name="isActive">真只取生效记录，假只取未生效记录，默认空不过滤</param>
    /// <param name="limit">单次返回上限，默认 512</param>
    /// <exception cref="ArgumentOutOfRangeException">返回条数不是正数时抛出</exception>
    public FurionDiscoveryQuery(string? pluginId = null, string? family = null, string? assemblyName = null, string? typeName = null, bool? isActive = null, int limit = 512)
    {
        PluginId = pluginId;
        Family = family;
        AssemblyName = assemblyName;
        TypeName = typeName;
        IsActive = isActive;
        Limit = limit;
    }

    /// <summary>
    /// 插件标识过滤，空表示不限插件
    /// </summary>
    public string? PluginId { get; init; }

    /// <summary>
    /// 发现族名过滤，空表示不限发现族
    /// </summary>
    public string? Family { get; init; }

    /// <summary>
    /// 来源程序集简单名过滤，空表示不限程序集
    /// </summary>
    public string? AssemblyName { get; init; }

    /// <summary>
    /// 实现类型全名过滤，空表示不限类型
    /// </summary>
    public string? TypeName { get; init; }

    /// <summary>
    /// 生效状态过滤，空表示不按状态过滤
    /// </summary>
    /// <remarks>
    /// 真只取生效记录，假只取未生效记录。
    /// </remarks>
    public bool? IsActive { get; init; }

    /// <summary>
    /// 单次返回上限，默认 512
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">取值不是正数时抛出</exception>
    public int Limit
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 1);
            field = value;
        }
    }
}
