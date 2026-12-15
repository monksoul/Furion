// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Collections;

namespace Furion.Hosting.Caching;

/// <summary>
/// 缓存锚点反射工具
/// </summary>
/// <remarks>
/// 装载上下文是插件专属的可回收程序集加载上下文。
/// 取不到成员时返回空或零。
/// </remarks>
internal static partial class FurionCacheReflection
{
    /// <summary>
    /// 创建同类型字典并沿用可用的比较器
    /// </summary>
    /// <param name="current">原字典</param>
    /// <returns>新字典，无法创建时为空</returns>
    private static IDictionary? CreateReplacementDictionary(IDictionary current)
    {
        var type = current.GetType();
        var comparerProperty = type.GetProperty("Comparer", BindingFlags.Instance | BindingFlags.Public);
        object? comparer;
        try
        {
            comparer = comparerProperty?.GetValue(current);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }

        if (comparer is not null)
        {
            foreach (var constructor in type.GetConstructors(BindingFlags.Instance | BindingFlags.Public))
            {
                var parameters = constructor.GetParameters();
                if (parameters.Length == 1 && parameters[0].ParameterType.IsInstanceOfType(comparer))
                {
                    try
                    {
                        if (constructor.Invoke([comparer]) is IDictionary replacement)
                        {
                            return replacement;
                        }
                    }
                    catch (Exception exception) when (exception is not OperationCanceledException)
                    {
                        return null;
                    }
                }
            }
        }

        try
        {
            return Activator.CreateInstance(type) as IDictionary;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>
    /// 在类型及基类上查找实例字段
    /// </summary>
    /// <param name="type">起点类型</param>
    /// <param name="name">字段名</param>
    /// <returns>字段，找不到时为空</returns>
    public static FieldInfo? FindInstanceFieldInHierarchy(Type type, string name)
    {
        for (var current = type; current is not null; current = current.BaseType)
        {
            if (current.GetField(name, InstanceMembers) is { } field)
            {
                return field;
            }
        }

        return null;
    }

}
