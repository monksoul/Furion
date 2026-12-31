// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;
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
    /// 已解析的默认上下文类型，按全名缓存
    /// </summary>
    private static readonly ConcurrentDictionary<string, Type> s_resolvedTypes = new(StringComparer.Ordinal);

    /// <summary>
    /// 缓存键类型的实例字段，按弱键缓存
    /// </summary>
    private static readonly ConditionalWeakTable<Type, FieldInfo[]> s_keyFields = new();

    /// <summary>
    /// 实例公开与非公开成员绑定标记
    /// </summary>
    public const BindingFlags InstanceMembers = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>
    /// 静态公开与非公开成员绑定标记
    /// </summary>
    public const BindingFlags StaticMembers = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;

    /// <summary>
    /// 判断类型是否归属指定装载上下文
    /// </summary>
    /// <remarks>
    /// 泛型参数、数组与引用元素类型一并判定。
    /// </remarks>
    /// <param name="type">待判断类型</param>
    /// <param name="context">插件装载上下文</param>
    /// <returns>归属一致时返回真</returns>
    /// <exception cref="ArgumentNullException">待判断类型为空时抛出</exception>
    public static bool OwnedByContext(Type type, AssemblyLoadContext context)
    {
        ArgumentNullException.ThrowIfNull(type);
        return OwnedByTypeGraph(type, context, assembly: null);
    }

    /// <summary>
    /// 判断类型是否归属指定程序集
    /// </summary>
    /// <remarks>
    /// 泛型参数、数组与引用元素类型一并判定。
    /// </remarks>
    /// <param name="type">待判断类型</param>
    /// <param name="assembly">插件入口程序集</param>
    /// <returns>归属一致时返回真</returns>
    /// <exception cref="ArgumentNullException">待判断类型或程序集为空时抛出</exception>
    public static bool OwnedByAssembly(Type type, Assembly assembly)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(assembly);
        return OwnedByTypeGraph(type, loadContext: null, assembly);
    }

    /// <summary>
    /// 按装载上下文或程序集判定类型图归属
    /// </summary>
    /// <param name="type">待判断类型</param>
    /// <param name="loadContext">插件装载上下文，为空时不按上下文判定</param>
    /// <param name="assembly">插件入口程序集，为空时不按程序集判定</param>
    /// <returns>归属一致时返回真</returns>
    private static bool OwnedByTypeGraph(Type type, AssemblyLoadContext? loadContext, Assembly? assembly)
    {
        if (MatchesOwner(type, loadContext, assembly))
        {
            return true;
        }

        if (type.IsGenericType)
        {
            foreach (var argument in type.GetGenericArguments())
            {
                if (OwnedByTypeGraph(argument, loadContext, assembly))
                {
                    return true;
                }
            }
        }

        if (type is { IsArray: false, IsByRef: false })
        {
            return false;
        }

        var elementType = type.GetElementType();
        return elementType is not null && OwnedByTypeGraph(elementType, loadContext, assembly);
    }

    /// <summary>
    /// 判断类型本身是否命中归属条件
    /// </summary>
    /// <param name="type">待判断类型</param>
    /// <param name="loadContext">插件装载上下文，为空时不按上下文判定</param>
    /// <param name="assembly">插件入口程序集，为空时不按程序集判定</param>
    /// <returns>命中任一归属条件时返回真</returns>
    private static bool MatchesOwner(Type type, AssemblyLoadContext? loadContext, Assembly? assembly) =>
        (loadContext is not null && ReferenceEquals(AssemblyLoadContext.GetLoadContext(type.Assembly), loadContext))
        || (assembly is not null && ReferenceEquals(type.Assembly, assembly));

    /// <summary>
    /// 判断类型是否归属插件
    /// </summary>
    /// <remarks>
    /// 装载上下文或入口程序集任一命中即归属一致。
    /// </remarks>
    /// <param name="type">待判断类型</param>
    /// <param name="context">缓存失效上下文</param>
    /// <returns>归属一致时返回真</returns>
    /// <exception cref="ArgumentNullException">待判断类型或缓存失效上下文为空时抛出</exception>
    public static bool OwnedByPlugin(Type type, FurionCacheEvictionContext context)
    {
        ArgumentNullException.ThrowIfNull(type);
        ArgumentNullException.ThrowIfNull(context);
        return OwnedByContext(type, context.LoadContext) || OwnedByAssembly(type, context.PluginAssembly);
    }

    /// <summary>
    /// 判断缓存键是否引用指定装载上下文中的类型
    /// </summary>
    /// <param name="key">缓存键</param>
    /// <param name="context">插件装载上下文</param>
    /// <returns>键引用插件类型时返回真</returns>
    /// <exception cref="ArgumentNullException">缓存键或装载上下文为空时抛出</exception>
    public static bool KeyReferencesContext(object key, AssemblyLoadContext context)
    {
        ArgumentNullException.ThrowIfNull(key);
        ArgumentNullException.ThrowIfNull(context);

        if (ReferencesContext(key, context))
        {
            return true;
        }

        foreach (var field in s_keyFields.GetValue(key.GetType(), static type => type.GetFields(InstanceMembers)))
        {
            if (ReferencesContext(field.GetValue(key), context))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 判断缓存键或值是否直接引用指定装载上下文
    /// </summary>
    /// <remarks>
    /// 支持类型、程序集、成员、委托与插件实例。
    /// 泛型实参和数组元素含插件类型时也命中。
    /// 不遍历对象图，不读取属性。
    /// </remarks>
    /// <param name="value">待判定对象</param>
    /// <param name="context">插件装载上下文</param>
    /// <returns>直接引用指定上下文时返回真</returns>
    /// <exception cref="ArgumentNullException">装载上下文为空时抛出</exception>
    public static bool ReferencesContext(object? value, AssemblyLoadContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        switch (value)
        {
            case null:
                return false;
            case Type type:
                return OwnedByContext(type, context);
            case Assembly assembly:
                return ReferenceEquals(AssemblyLoadContext.GetLoadContext(assembly), context);
            case MemberInfo { DeclaringType: not null } member:
                return OwnedByContext(member.DeclaringType, context);
            case Delegate callback:
                return DelegateReferencesContext(callback, context);
            default:
                return OwnedByContext(value.GetType(), context);
        }
    }

    /// <summary>
    /// 判断有限字段图是否引用指定装载上下文
    /// </summary>
    /// <remarks>
    /// 只读取实例字段和数组元素，不调用插件代码。
    /// 达到预算或字段无法读取时，未完成标记为真。
    /// </remarks>
    /// <param name="value">待判定对象</param>
    /// <param name="context">插件装载上下文</param>
    /// <param name="maxDepth">最多读取的字段层数</param>
    /// <param name="incomplete">预算耗尽或字段无法读取时为真</param>
    /// <returns>确认引用指定上下文时返回真</returns>
    /// <exception cref="ArgumentNullException">装载上下文为空时抛出</exception>
    public static bool ReferencesContextGraph(object? value, AssemblyLoadContext context, int maxDepth, out bool incomplete)
    {
        ArgumentNullException.ThrowIfNull(context);
        incomplete = false;
        if (ReferencesContext(value, context))
        {
            return true;
        }

        if (value is null || maxDepth <= 0)
        {
            return false;
        }

        var budget = 128;
        return Walk(value, context, maxDepth, new HashSet<object>(ReferenceEqualityComparer.Instance), ref budget, ref incomplete);
    }

    /// <summary>
    /// 沿实例字段与数组元素有界查找上下文引用
    /// </summary>
    /// <param name="value">当前对象</param>
    /// <param name="context">插件装载上下文</param>
    /// <param name="depth">剩余字段层数</param>
    /// <param name="visited">已访问引用对象</param>
    /// <param name="budget">剩余访问节点预算</param>
    /// <param name="incomplete">遍历预算耗尽或字段无法读取时为真</param>
    /// <returns>确认引用时返回真</returns>
    private static bool Walk(
        object? value,
        AssemblyLoadContext context,
        int depth,
        HashSet<object> visited,
        ref int budget,
        ref bool incomplete)
    {
        if (value is null)
        {
            return false;
        }

        if (ReferencesContext(value, context))
        {
            return true;
        }

        if (value is Type or Assembly or MemberInfo)
        {
            return false;
        }

        if (depth <= 0)
        {
            return false;
        }

        var type = value.GetType();
        if (type.IsPrimitive || type.IsEnum
            || value is string or decimal or DateTime or DateTimeOffset or TimeSpan or Guid)
        {
            return false;
        }

        if (--budget < 0)
        {
            incomplete = true;
            return false;
        }

        if (value is Array array)
        {
            var elementType = type.GetElementType();
            if (elementType is not null && (elementType.IsPrimitive || elementType.IsEnum || elementType == typeof(string)))
            {
                return false;
            }

            foreach (var item in array)
            {
                if (incomplete)
                {
                    return false;
                }

                if (Walk(item, context, depth - 1, visited, ref budget, ref incomplete))
                {
                    return true;
                }
            }

            return false;
        }

        if (!type.IsValueType && !visited.Add(value))
        {
            return false;
        }

        FieldInfo[] fields;
        try
        {
            fields = GatherInstanceFields(type);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            incomplete = true;
            return false;
        }

        foreach (var field in fields)
        {
            if (incomplete)
            {
                return false;
            }

            object? child;
            try
            {
                child = field.GetValue(value);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                incomplete = true;
                continue;
            }

            if (Walk(child, context, depth - 1, visited, ref budget, ref incomplete))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 剔除容器里键或值引用指定装载上下文的条目
    /// </summary>
    /// <remarks>
    /// 支持非并发字典、列表与结构体数组，列表与结构体数组只按键字段判断。
    /// 并发字典用 <see cref="EvictOwnedKeys" />。
    /// </remarks>
    /// <param name="container">容器对象</param>
    /// <param name="context">插件装载上下文</param>
    /// <returns>移除条目数</returns>
    /// <exception cref="ArgumentNullException">参数为空时抛出</exception>
    public static int EvictOwnedEntries(object container, AssemblyLoadContext context)
    {
        ArgumentNullException.ThrowIfNull(container);
        ArgumentNullException.ThrowIfNull(context);

        if (container is Array array)
        {
            var elementType = array.GetType().GetElementType();
            var keyField = elementType?.GetField("key", InstanceMembers) ??
                           elementType?.GetField("Key", InstanceMembers);
            if (elementType is null || keyField is null || !elementType.IsValueType)
            {
                return 0;
            }

            var empty = Activator.CreateInstance(elementType);
            var removedFromArray = 0;
            for (var index = 0; index < array.Length; index++)
            {
                if (array.GetValue(index) is { } item && keyField.GetValue(item) is { } key &&
                    KeyReferencesContext(key, context))
                {
                    array.SetValue(empty, index);
                    removedFromArray++;
                }
            }

            return removedFromArray;
        }

        if (container is IDictionary dictionary)
        {
            var ownedKeys = new List<object>();
            foreach (var key in dictionary.Keys)
            {
                if (key is not null && KeyOrValueReferences(dictionary, key, context))
                {
                    ownedKeys.Add(key);
                }
            }

            foreach (var key in ownedKeys)
            {
                dictionary.Remove(key);
            }

            return ownedKeys.Count;
        }

        if (container is IList list)
        {
            var removedFromList = 0;
            for (var index = list.Count - 1; index >= 0; index--)
            {
                var item = list[index];
                var keyField = item?.GetType().GetField("key", InstanceMembers) ??
                               item?.GetType().GetField("Key", InstanceMembers);
                if (keyField?.GetValue(item) is { } key && KeyReferencesContext(key, context))
                {
                    list.RemoveAt(index);
                    removedFromList++;
                }
            }

            return removedFromList;
        }

        return 0;
    }

    /// <summary>
    /// 判断委托是否引用指定装载上下文里的代码
    /// </summary>
    /// <param name="callback">待判定委托</param>
    /// <param name="context">插件装载上下文</param>
    /// <returns>委托目标或方法声明类型属于插件返回真</returns>
    /// <exception cref="ArgumentNullException">参数为空时抛出</exception>
    public static bool DelegateReferencesContext(Delegate callback, AssemblyLoadContext context)
    {
        ArgumentNullException.ThrowIfNull(callback);
        ArgumentNullException.ThrowIfNull(context);

        foreach (var handler in callback.GetInvocationList())
        {
            if (handler.Target is { } target && OwnedByContext(target.GetType(), context))
            {
                return true;
            }

            if (handler.Method.DeclaringType is { } declaring && OwnedByContext(declaring, context))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 剔除多播委托中引用插件装载上下文的处理器
    /// </summary>
    /// <param name="handlers">原始多播委托</param>
    /// <param name="context">插件装载上下文</param>
    /// <returns>剔除后的多播委托，全部剔除时返回空</returns>
    /// <exception cref="ArgumentNullException">装载上下文为空时抛出</exception>
    public static Delegate? RemoveOwnedHandlers(Delegate? handlers, AssemblyLoadContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (handlers is null)
        {
            return null;
        }

        var invocationList = handlers.GetInvocationList();
        var kept = invocationList.Where(callback => !DelegateReferencesContext(callback, context)).ToArray();
        if (kept.Length == invocationList.Length)
        {
            return handlers;
        }

        return kept.Length == 0 ? null : Delegate.Combine(kept);
    }

    /// <summary>
    /// 剔除并发字典中键或值引用指定装载上下文的条目
    /// </summary>
    /// <param name="dictionary">待清理字典</param>
    /// <param name="context">插件装载上下文</param>
    /// <returns>移除条目数</returns>
    /// <exception cref="ArgumentNullException">参数为空时抛出</exception>
    public static int EvictOwnedKeys(IDictionary dictionary, AssemblyLoadContext context)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        ArgumentNullException.ThrowIfNull(context);

        var dictionaryType = dictionary.GetType();
        if (!dictionaryType.IsGenericType ||
            dictionaryType.GetGenericTypeDefinition() != typeof(ConcurrentDictionary<,>))
        {
            return 0;
        }

        var valueType = dictionaryType.GetGenericArguments()[1];
        var tryRemove = dictionaryType.GetMethod("TryRemove",
            [dictionaryType.GetGenericArguments()[0], valueType.MakeByRefType()]);
        if (tryRemove is null)
        {
            return 0;
        }

        var ownedKeys = new List<object>();
        foreach (var key in dictionary.Keys)
        {
            if (key is not null && KeyOrValueReferences(dictionary, key, context))
            {
                ownedKeys.Add(key);
            }
        }

        var removed = 0;
        foreach (var key in ownedKeys)
        {
            if (tryRemove.Invoke(dictionary, [key, null]) is true)
            {
                removed++;
            }
        }

        return removed;
    }

    /// <summary>
    /// 取线程安全存储内部的并发字典
    /// </summary>
    /// <param name="store">存储实例</param>
    /// <returns>并发字典，不是线程安全存储时返回空</returns>
    public static IDictionary? FindConcurrentStore(object? store)
    {
        var field = store?.GetType().GetField("_concurrentStore", InstanceMembers);
        return field?.GetValue(store) as IDictionary;
    }

    /// <summary>
    /// 按全名在默认装载上下文中查找类型
    /// </summary>
    /// <param name="fullName">类型全名</param>
    /// <returns>类型，未找到返回空</returns>
    public static Type? FindTypeByName(string fullName)
    {
        if (s_resolvedTypes.TryGetValue(fullName, out var cached))
        {
            return cached;
        }

        foreach (var assembly in AssemblyLoadContext.Default.Assemblies)
        {
            try
            {
                if (assembly.GetType(fullName, throwOnError: false) is { } type)
                {
                    s_resolvedTypes[fullName] = type;
                    return type;
                }
            }
            catch (Exception)
            {
            }
        }

        return null;
    }

    /// <summary>
    /// 查找默认装载上下文里的全部同名类型
    /// </summary>
    /// <param name="fullName">类型全名</param>
    /// <returns>全部副本，按程序集加载顺序排列</returns>
    public static IReadOnlyList<Type> FindTypesByName(string fullName)
    {
        var types = new List<Type>();
        foreach (var assembly in AssemblyLoadContext.Default.Assemblies)
        {
            try
            {
                if (assembly.GetType(fullName, throwOnError: false) is { } type)
                {
                    types.Add(type);
                }
            }
            catch (Exception)
            {
            }
        }

        return types;
    }

    /// <summary>
    /// 读取程序集里的全部类型
    /// </summary>
    /// <param name="assembly">待检查程序集</param>
    /// <returns>类型序列，加载失败时只含成功的类型</returns>
    public static IEnumerable<Type> GetAccessibleTypes(Assembly assembly)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            return [.. exception.Types.Where(static type => type is not null).Cast<Type>()];
        }
    }

    /// <summary>
    /// 收集类型继承链上的全部实例字段
    /// </summary>
    /// <param name="type">字段持有者类型</param>
    /// <returns>实例字段数组</returns>
    public static FieldInfo[] GatherInstanceFields(Type type)
    {
        var fields = new HashSet<FieldInfo>();
        var current = type;
        while (current is not null && current != typeof(object))
        {
            foreach (var field in current.GetFields(InstanceMembers))
            {
                fields.Add(field);
            }

            current = current.BaseType;
        }

        return [.. fields];
    }

    /// <summary>
    /// 收集类型继承链上的并发字典实例字段
    /// </summary>
    /// <param name="type">字段持有者类型</param>
    /// <returns>并发字典字段数组</returns>
    public static FieldInfo[] GatherDictionaryFields(Type type)
    {
        var fields = new HashSet<FieldInfo>();
        var current = type;
        while (current is not null && current != typeof(object))
        {
            foreach (var field in current.GetFields(InstanceMembers))
            {
                if (IsConcurrentDictionary(field.FieldType))
                {
                    fields.Add(field);
                }
            }

            current = current.BaseType;
        }

        return [.. fields];
    }

    /// <summary>
    /// 判断字典能否在并发读写时安全删除条目
    /// </summary>
    /// <remarks>
    /// 并发字典与已同步字典可以，其余不可以。
    /// </remarks>
    /// <param name="dictionary">待判断字典</param>
    /// <returns>可以安全删除时返回真</returns>
    /// <exception cref="ArgumentNullException">字典为空时抛出</exception>
    public static bool IsSafeForConcurrentMutation(IDictionary dictionary)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        var type = dictionary.GetType();
        if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ConcurrentDictionary<,>))
        {
            return true;
        }

        return dictionary.IsSynchronized;
    }

    /// <summary>
    /// 剔除字段字典里归属插件的条目
    /// </summary>
    /// <remarks>
    /// 类型支持时普通字典替换沿用原比较器，读取方只会看到旧表或新表。
    /// 复制期间与宿主写入冲突时返回假，由调用方登记失败并走待重启。
    /// </remarks>
    /// <param name="field">字典字段</param>
    /// <param name="host">字段所属对象，静态字段传空</param>
    /// <param name="shouldRemove">按键判断是否剔除</param>
    /// <param name="removed">剔除条目数</param>
    /// <returns>成功返回真，冲突或无法替换时返回假</returns>
    /// <exception cref="ArgumentNullException">字段或判断委托为空时抛出</exception>
    public static bool TryReplaceOwnedEntries(FieldInfo field, object? host, Func<object, bool> shouldRemove, out int removed)
    {
        ArgumentNullException.ThrowIfNull(field);
        ArgumentNullException.ThrowIfNull(shouldRemove);
        removed = 0;
        if (field.GetValue(host) is not IDictionary current)
        {
            return true;
        }

        if (IsSafeForConcurrentMutation(current))
        {
            var ownedKeys = new List<object>();
            foreach (var key in current.Keys)
            {
                if (key is not null && shouldRemove(key))
                {
                    ownedKeys.Add(key);
                }
            }

            foreach (var key in ownedKeys)
            {
                current.Remove(key);
            }

            removed = ownedKeys.Count;
            return true;
        }

        try
        {
            if (CreateReplacementDictionary(current) is not { } replacement)
            {
                return false;
            }

            foreach (DictionaryEntry entry in current)
            {
                if (entry.Key is not null && shouldRemove(entry.Key))
                {
                    removed++;
                    continue;
                }

                replacement.Add(entry.Key!, entry.Value);
            }

            field.SetValue(host, replacement);
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            removed = 0;
            return false;
        }
    }

    /// <summary>
    /// 判断字典是否包含键或值引用指定装载上下文的条目
    /// </summary>
    /// <param name="dictionary">待判断字典</param>
    /// <param name="context">插件装载上下文</param>
    /// <returns>包含插件条目时返回真</returns>
    /// <exception cref="ArgumentNullException">字典或上下文为空时抛出</exception>
    public static bool ContainsContextOwnedKeys(IDictionary dictionary, AssemblyLoadContext context)
    {
        ArgumentNullException.ThrowIfNull(dictionary);
        ArgumentNullException.ThrowIfNull(context);
        try
        {
            foreach (var key in dictionary.Keys)
            {
                if (key is not null && KeyOrValueReferences(dictionary, key, context))
                {
                    return true;
                }
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return true;
        }

        return false;
    }

    /// <summary>
    /// 判断字典条目的键或值是否引用插件
    /// </summary>
    /// <param name="dictionary">待判断字典</param>
    /// <param name="key">条目键</param>
    /// <param name="context">插件装载上下文</param>
    /// <returns>键或值引用插件时返回真</returns>
    private static bool KeyOrValueReferences(IDictionary dictionary, object key, AssemblyLoadContext context) =>
        KeyReferencesContext(key, context)
        || ReferencesContextGraph(dictionary[key], context, 2, out _);

    /// <summary>
    /// 判断类型是否并发字典
    /// </summary>
    /// <param name="type">待判断类型</param>
    /// <returns>是并发字典时返回真</returns>
    public static bool IsConcurrentDictionary(Type type)
    {
        return type.IsGenericType && type.GetGenericTypeDefinition() == typeof(ConcurrentDictionary<,>);
    }

    /// <summary>
    /// 剔除宿主并发字典中归属插件的条目
    /// </summary>
    /// <remarks>
    /// 提供装载上下文时只移除键引用该上下文的条目。
    /// 不提供时清空整表。
    /// </remarks>
    /// <param name="host">缓存宿主对象</param>
    /// <param name="fieldCache">宿主类型到字典字段的弱键缓存</param>
    /// <param name="context">插件装载上下文，默认空表示整表清空</param>
    /// <returns>移除条目数或清空的表数</returns>
    /// <exception cref="ArgumentNullException">宿主对象或字段缓存为空时抛出</exception>
    public static int ClearConcurrentDictionaries(object host, ConditionalWeakTable<Type, FieldInfo[]> fieldCache, AssemblyLoadContext? context = null)
    {
        ArgumentNullException.ThrowIfNull(host);
        ArgumentNullException.ThrowIfNull(fieldCache);
        var count = 0;
        foreach (var field in fieldCache.GetValue(host.GetType(), static type => GatherDictionaryFields(type)))
        {
            var value = field.GetValue(host);
            if (context is not null && value is IDictionary dictionary && IsConcurrentDictionary(dictionary))
            {
                count += RemoveContextKeys(dictionary, context);
                continue;
            }

            if (!TryClearDictionary(value))
            {
                continue;
            }

            count++;
        }

        return count;
    }

    /// <summary>
    /// 移除并发字典中键引用指定装载上下文的条目
    /// </summary>
    /// <param name="dictionary">并发字典</param>
    /// <param name="context">插件装载上下文</param>
    /// <returns>移除条目数</returns>
    private static int RemoveContextKeys(IDictionary dictionary, AssemblyLoadContext context)
    {
        var removed = 0;
        foreach (var key in dictionary.Keys.Cast<object>().ToArray())
        {
            if (KeyReferencesContext(key, context) && dictionary.Contains(key))
            {
                dictionary.Remove(key);
                removed++;
            }
        }

        return removed;
    }

    /// <summary>
    /// 判断字典是否为并发字典
    /// </summary>
    /// <param name="dictionary">字典对象</param>
    /// <returns>并发字典返回真</returns>
    private static bool IsConcurrentDictionary(IDictionary dictionary) => IsConcurrentDictionary(dictionary.GetType());

    /// <summary>
    /// 清空字典对象
    /// </summary>
    /// <param name="value">字典对象</param>
    /// <returns>清空成功时返回真</returns>
    public static bool TryClearDictionary(object? value)
    {
        if (value is not IDictionary dictionary)
        {
            return false;
        }

        dictionary.Clear();
        return true;
    }

    /// <summary>
    /// 移除并发字典里归属插件的类型或成员键条目
    /// </summary>
    /// <param name="dictionary">待清理的并发字典</param>
    /// <param name="context">插件装载上下文</param>
    /// <param name="assembly">插件入口程序集，默认空时只按上下文判定</param>
    /// <returns>移除条目数</returns>
    public static int RemoveTypeKeyedConcurrentEntries(object dictionary, AssemblyLoadContext context,
        Assembly? assembly = null)
    {
        if (dictionary is null || !IsConcurrentDictionary(dictionary.GetType()))
        {
            return 0;
        }

        var dictionaryType = dictionary.GetType();
        var keyType = dictionaryType.GetGenericArguments()[0];
        if (keyType != typeof(Type) && !typeof(MemberInfo).IsAssignableFrom(keyType))
        {
            return 0;
        }

        var valueType = dictionaryType.GetGenericArguments()[1];
        var tryRemove = dictionaryType.GetMethod("TryRemove", InstanceMembers, null,
            [keyType, valueType.MakeByRefType()], null);
        if (dictionaryType.GetProperty("Keys", InstanceMembers)?.GetValue(dictionary) is not IEnumerable keys || tryRemove is null)
        {
            return 0;
        }

        var removed = 0;
        foreach (var key in keys.Cast<object>().ToList())
        {
            var owned = key switch
            {
                Type keyTypeValue => OwnedByContext(keyTypeValue, context) ||
                                     (assembly is not null && OwnedByAssembly(keyTypeValue, assembly)),
                MemberInfo member => member.DeclaringType is not null &&
                                     (OwnedByContext(member.DeclaringType, context) || (assembly is not null &&
                                         OwnedByAssembly(member.DeclaringType, assembly))),
                _ => false
            };
            if (!owned)
            {
                continue;
            }

            if (tryRemove.Invoke(dictionary, [key, null]) is true)
            {
                removed++;
            }
        }

        return removed;
    }

    /// <summary>
    /// 移除类型键并发字典里归属插件的条目
    /// </summary>
    /// <param name="dictionary">待清理字典</param>
    /// <param name="dictionaryType">字典封闭类型</param>
    /// <param name="context">插件装载上下文</param>
    /// <param name="assembly">插件入口程序集，默认空时只按上下文判定</param>
    /// <returns>移除条目数</returns>
    public static int RemoveTypeKeyedEntriesOwnedBy(IDictionary dictionary, Type dictionaryType,
        AssemblyLoadContext context, Assembly? assembly = null)
    {
        var valueType = dictionaryType.GetGenericArguments()[1];
        var tryRemove = dictionaryType.GetMethod("TryRemove", [typeof(Type), valueType.MakeByRefType()]);
        if (tryRemove is null)
        {
            return 0;
        }

        var ownedKeys = new List<Type>();
        foreach (var key in dictionary.Keys)
        {
            if (key is Type type && (OwnedByContext(type, context) ||
                                     (assembly is not null && OwnedByAssembly(type, assembly))))
            {
                ownedKeys.Add(type);
            }
        }

        var removed = 0;
        foreach (var key in ownedKeys)
        {
            var arguments = new object?[] { key, null };
            if (tryRemove.Invoke(dictionary, arguments) is true)
            {
                removed++;
            }
        }

        return removed;
    }
}
