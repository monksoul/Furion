// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting.Caching;
using Furion.Hosting.Mvc.Views;
using Furion.Plugins.Runtime;
using System.Collections;
using System.Runtime.Loader;

namespace Furion.Tests;

/// <summary>
/// MVC 属性助手缓存的多副本清理测试
/// </summary>
/// <remarks>
/// 共享框架里同一类型可能随多个程序集各装一份，清理必须覆盖全部副本。
/// </remarks>
public sealed class FurionMvcPropertyHelperCacheTests
{
    /// <summary>
    /// 属性助手类型全名
    /// </summary>
    private const string PropertyHelperTypeName = "Microsoft.Extensions.Internal.PropertyHelper";

    /// <summary>
    /// 验证按全名查找类型返回每个已加载程序集的副本
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task FindTypesByName_ReturnsEveryLoadedCopy(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var expected = AssemblyLoadContext.Default.Assemblies
            .Select(static assembly =>
            {
                try
                {
                    return assembly.GetType(PropertyHelperTypeName, throwOnError: false);
                }
                catch (Exception)
                {
                    return null;
                }
            })
            .Where(static type => type is not null)
            .Select(static type => type!)
            .Distinct()
            .Count();

        var actual = FurionCacheReflection.FindTypesByName(PropertyHelperTypeName);

        await Assert.That(actual.Count).IsEqualTo(expected);
        await Assert.That(actual.Select(static type => type.Assembly).Distinct().Count()).IsEqualTo(actual.Count);
    }

    /// <summary>
    /// 验证静态字典发现保留不同程序集里的同名类型字段
    /// </summary>
    /// <remarks>
    /// 去重只应去掉同一字段的重复枚举，不能把不同程序集的同名副本合成一条。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task GetStaticTypeKeyedDictionaryFields_KeepsEveryAssemblyCopy(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var copies = FurionCacheReflection.FindTypesByName(PropertyHelperTypeName).Count;
        var fields = FurionMvcCacheAnchor.GetStaticTypeKeyedDictionaryFields(null, out _)
            .Where(static field => string.Equals(field.DeclaringType?.FullName, PropertyHelperTypeName, StringComparison.Ordinal))
            .Select(static field => field.DeclaringType!.Assembly)
            .Distinct()
            .Count();

        await Assert.That(fields).IsEqualTo(copies);
    }

    /// <summary>
    /// 验证静态缓存扫描报出引用旧装载上下文的属性助手条目
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task FindContextReferences_DetectsPropertyHelperCacheEntries(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var copies = FurionCacheReflection.FindTypesByName(PropertyHelperTypeName);
        if (copies.Count == 0)
        {
            return;
        }

        var loadContext = new AssemblyLoadContext("property-helper-scan", isCollectible: true);
        var seeded = new List<(IDictionary Dictionary, Type ValueType)>();
        Type? pluginType = null;
        try
        {
            var assembly = loadContext.LoadFromAssemblyPath(typeof(FurionMvcPropertyHelperCacheTests).Assembly.Location);
            pluginType = assembly.GetTypes().First(static type => type.FullName?.Contains(nameof(FurionMvcPropertyHelperCacheTests), StringComparison.Ordinal) == true);
            foreach (var copy in copies)
            {
                foreach (var field in copy.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (field.GetValue(null) is not IDictionary dictionary)
                    {
                        continue;
                    }

                    var valueType = field.FieldType.GetGenericArguments().LastOrDefault();
                    if (valueType is null)
                    {
                        continue;
                    }

                    object? value = valueType.IsArray
                        ? Array.CreateInstance(valueType.GetElementType()!, 0)
                        : valueType.IsValueType ? Activator.CreateInstance(valueType) : null;
                    dictionary[pluginType] = value;
                    seeded.Add((dictionary, valueType));
                }
            }

            var scan = FurionMvcCacheAnchor.FindContextReferences(loadContext, TimeSpan.FromSeconds(2), includeExpressionCaches: true);

            await Assert.That(scan.References.Any(static reference => reference.Field.Contains("PropertyHelper", StringComparison.Ordinal))).IsTrue();
        }
        finally
        {
            if (pluginType is not null)
            {
                foreach (var entry in seeded)
                {
                    entry.Dictionary.Remove(pluginType);
                }
            }

            loadContext.Unload();
        }
    }

    /// <summary>
    /// 验证驱逐属性助手缓存时清理每个类型副本
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task EvictPropertyHelperCache_ClearsEveryTypeCopy(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var copies = FurionCacheReflection.FindTypesByName(PropertyHelperTypeName);
        if (copies.Count == 0)
        {
            return;
        }

        var loadContext = new AssemblyLoadContext("property-helper-eviction", isCollectible: true);
        var seeded = new List<(IDictionary Dictionary, Type ValueType)>();
        Type? pluginType = null;
        try
        {
            var assembly = loadContext.LoadFromAssemblyPath(typeof(FurionMvcPropertyHelperCacheTests).Assembly.Location);
            pluginType = assembly.GetTypes().First(static type => type.FullName?.Contains(nameof(FurionMvcPropertyHelperCacheTests), StringComparison.Ordinal) == true);
            foreach (var copy in copies)
            {
                foreach (var field in copy.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    if (field.GetValue(null) is not IDictionary dictionary)
                    {
                        continue;
                    }

                    var valueType = field.FieldType.GetGenericArguments().LastOrDefault();
                    if (valueType is null)
                    {
                        continue;
                    }

                    try
                    {
                        object? value = valueType.IsArray
                            ? Array.CreateInstance(valueType.GetElementType()!, 0)
                            : valueType.IsValueType ? Activator.CreateInstance(valueType) : null;
                        dictionary[pluginType] = value;
                        seeded.Add((dictionary, valueType));
                    }
                    catch (Exception)
                    {
                    }
                }
            }

            await Assert.That(seeded).IsNotEmpty();

            var context = new FurionCacheEvictionContext("plugin.property-helper", assembly, loadContext, new ServiceCollection().BuildServiceProvider());
            FurionMvcCacheAnchor.EvictPropertyHelperCache(context, NullLogger.Instance);

            foreach (var entry in seeded)
            {
                await Assert.That(entry.Dictionary.Contains(pluginType)).IsFalse();
            }
        }
        finally
        {
            if (pluginType is not null)
            {
                foreach (var entry in seeded)
                {
                    entry.Dictionary.Remove(pluginType);
                }
            }

            loadContext.Unload();
        }
    }
}
