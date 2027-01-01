// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Collections;

namespace Furion.Hosting.Caching;

/// <summary>
/// 静态回调与静态事件字段扫描工具
/// </summary>
/// <remarks>
/// 提供委托字段、委托键字典字段与实例事件宿主的发现和扫描。
/// 单个程序集的字段清单按程序集缓存。
/// 扫描超过时间上限时返回已发现的部分。
/// </remarks>
internal static class FurionStaticCallbackReflection
{
    /// <summary>
    /// 各程序集已发现的回调字段
    /// </summary>
    private static readonly ConditionalWeakTable<Assembly, FieldInfo[]> s_assemblyFields = new();

    /// <summary>
    /// 静态字段发现锁
    /// </summary>
    private static readonly Lock s_discoveryLock = new();

    /// <summary>
    /// 全部静态回调字段缓存
    /// </summary>
    private static FieldInfo[]? s_staticFields;

    /// <summary>
    /// 已发现字段对应的程序集签名
    /// </summary>
    private static string? s_assemblySignature;

    /// <summary>
    /// 取进程级静态回调字段
    /// </summary>
    /// <remarks>
    /// 返回项可能是委托字段，也可能是委托键字典字段。
    /// 到点未扫完的程序集不加入缓存。
    /// </remarks>
    /// <param name="logger">日志记录器，默认空表示不写日志</param>
    /// <param name="truncated">是否因时间上限提前结束</param>
    /// <param name="deadline">绝对截止时间戳，默认空表示使用默认预算</param>
    /// <returns>静态回调字段清单</returns>
    internal static FieldInfo[] GetStaticFields(ILogger? logger, out bool truncated, long? deadline = null)
    {
        var assemblies = AppDomain.CurrentDomain.GetAssemblies();
        var signature = BuildAssemblySignature(assemblies);
        truncated = false;
        var cached = Volatile.Read(ref s_staticFields);
        if (cached is not null && string.Equals(Volatile.Read(ref s_assemblySignature), signature, StringComparison.Ordinal))
        {
            return cached;
        }

        lock (s_discoveryLock)
        {
            cached = s_staticFields;
            if (cached is not null && s_assemblySignature == signature)
            {
                return cached;
            }

            var fields = new List<FieldInfo>();
            var discoveryTruncated = false;
            var effectiveDeadline = deadline ?? Stopwatch.GetTimestamp() + (Stopwatch.Frequency * 3 / 4);
            var scanOrder = assemblies
                .Where(static assembly => !assembly.IsCollectible && !assembly.IsDynamic && IsCacheHostAssembly(assembly))
                .OrderBy(static assembly => assembly.GetName().Name!.StartsWith("Furion", StringComparison.Ordinal) ? 0 : 1)
                .ThenBy(static assembly => assembly.GetName().Name, StringComparer.Ordinal)
                .ToArray();
            foreach (var assembly in scanOrder)
            {
                if (s_assemblyFields.TryGetValue(assembly, out var cachedFields))
                {
                    fields.AddRange(cachedFields);
                    continue;
                }

                if (Stopwatch.GetTimestamp() >= effectiveDeadline)
                {
                    discoveryTruncated = true;
                    break;
                }

                Type[] types;
                try
                {
                    types = assembly.GetTypes();
                }
                catch (ReflectionTypeLoadException exception)
                {
                    types = [.. exception.Types.Where(static type => type is not null).Cast<Type>()];
                }
                catch (Exception exception) when (exception is TypeLoadException or FileNotFoundException or NotSupportedException)
                {
                    continue;
                }

                var assemblyFields = new List<FieldInfo>();
                foreach (var type in types)
                {
                    if (Stopwatch.GetTimestamp() >= effectiveDeadline)
                    {
                        discoveryTruncated = true;
                        break;
                    }

                    assemblyFields.AddRange(EnumerateCallbackFields(type));
                }

                if (discoveryTruncated)
                {
                    break;
                }

                var completed = assemblyFields.ToArray();
                s_assemblyFields.AddOrUpdate(assembly, completed);
                fields.AddRange(completed);
            }

            var discovered = fields
                .GroupBy(static field => (field.DeclaringType?.Assembly.GetName().Name ?? string.Empty) + "!" + (field.DeclaringType?.FullName ?? string.Empty) + "." + field.Name, StringComparer.Ordinal)
                .Select(static group => group.First())
                .ToArray();
            truncated = discoveryTruncated;
            if (!discoveryTruncated)
            {
                Volatile.Write(ref s_staticFields, discovered);
                Volatile.Write(ref s_assemblySignature, signature);
            }
            else
            {
                logger?.LogDebug("Static callback field discovery reached its time budget; the partial list is returned once and not cached so a later inspection can retry.");
            }

            return discovered;
        }
    }

    /// <summary>
    /// 取需要检查的实例事件宿主
    /// </summary>
    /// <returns>宿主名称、运行时类型与实例</returns>
    internal static (string Name, Type HostType, object Target)[] GetInstanceHosts() =>
    [
        ("AppDomain", typeof(AppDomain), AppDomain.CurrentDomain),
        ("AssemblyLoadContext", typeof(AssemblyLoadContext), AssemblyLoadContext.Default)
    ];

    /// <summary>
    /// 取已知静态事件宿主的回调字段
    /// </summary>
    /// <returns>静态回调字段数组</returns>
    internal static FieldInfo[] GetStaticHostFields()
    {
        var fields = new List<FieldInfo>();
        foreach (var typeName in new[]
                 {
                     "System.Threading.Tasks.TaskScheduler",
                     "System.Console",
                     "System.ComponentModel.TypeDescriptor",
                     "System.Net.NetworkInformation.NetworkChange",
                     "System.Runtime.Loader.AssemblyLoadContext"
                 })
        {
            var hostType = FurionCacheReflection.FindTypeByName(typeName);
            if (hostType is null)
            {
                continue;
            }

            foreach (var field in hostType.GetFields(FurionCacheReflection.StaticMembers))
            {
                if (IsStaticCallbackField(field))
                {
                    fields.Add(field);
                }
            }
        }

        return [.. fields];
    }

    /// <summary>
    /// 判断字段是否委托字段或委托键字典字段
    /// </summary>
    /// <param name="field">待判断字段</param>
    /// <returns>命中时返回真</returns>
    internal static bool IsStaticCallbackField(FieldInfo field)
    {
        try
        {
            if (typeof(Delegate).IsAssignableFrom(field.FieldType))
            {
                return true;
            }

            if (field.FieldType.ContainsGenericParameters || !typeof(IDictionary).IsAssignableFrom(field.FieldType))
            {
                return false;
            }

            if (!field.FieldType.IsGenericType)
            {
                return false;
            }

            var keyType = field.FieldType.GetGenericArguments()[0];
            return typeof(Delegate).IsAssignableFrom(keyType);
        }
        catch (Exception exception) when (exception is TypeLoadException or FileNotFoundException)
        {
            return false;
        }
    }

    /// <summary>
    /// 判断字段值是否为委托键字典
    /// </summary>
    /// <param name="field">字段</param>
    /// <param name="value">字段值</param>
    /// <returns>委托键字典返回真</returns>
    internal static bool IsDelegateKeyedDictionary(FieldInfo field, object? value)
    {
        return value is IDictionary && !typeof(Delegate).IsAssignableFrom(field.FieldType) && IsStaticCallbackField(field);
    }

    /// <summary>
    /// 判断程序集是否可能持有进程级回调
    /// </summary>
    /// <param name="assembly">程序集</param>
    /// <returns>框架或大脑程序集返回真</returns>
    internal static bool IsCacheHostAssembly(Assembly assembly)
    {
        var name = assembly.GetName().Name;
        return name is not null
            && (name.StartsWith("System.", StringComparison.Ordinal)
                || name.StartsWith("Microsoft.", StringComparison.Ordinal)
                || name.StartsWith("Furion", StringComparison.Ordinal));
    }

    /// <summary>
    /// 收集类型上的静态回调字段
    /// </summary>
    /// <param name="holder">字段持有者类型</param>
    /// <returns>回调字段序列</returns>
    private static IEnumerable<FieldInfo> EnumerateCallbackFields(Type holder)
    {
        if (holder.IsGenericTypeDefinition)
        {
            yield break;
        }

        FieldInfo[] fields;
        try
        {
            fields = holder.GetFields(FurionCacheReflection.StaticMembers);
        }
        catch (Exception exception) when (exception is TypeLoadException or FileNotFoundException)
        {
            yield break;
        }

        foreach (var field in fields)
        {
            if (IsStaticCallbackField(field))
            {
                yield return field;
            }
        }
    }

    /// <summary>
    /// 拼接程序集签名
    /// </summary>
    /// <param name="assemblies">当前已装载程序集</param>
    /// <returns>按名称与版本排序拼接的签名</returns>
    private static string BuildAssemblySignature(Assembly[] assemblies)
    {
        var names = assemblies
            .Where(static assembly => !assembly.IsCollectible && !assembly.IsDynamic && IsCacheHostAssembly(assembly))
            .Select(static assembly => assembly.GetName())
            .Select(static name => name.Name + ":" + name.Version)
            .OrderBy(static name => name, StringComparer.Ordinal);
        return string.Join("|", names);
    }
}
