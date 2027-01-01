// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting.Caching;

/// <summary>
/// 缓存锚点反射工具
/// </summary>
/// <remarks>
/// 委托目标字段图按有界深度与节点预算遍历。
/// </remarks>
internal static partial class FurionCacheReflection
{
    /// <summary>
    /// 判断委托目标的有界字段图是否引用指定装载上下文
    /// </summary>
    /// <remarks>
    /// 只读取实例字段和数组元素，不调用插件代码。
    /// 达到节点预算后停止遍历。
    /// </remarks>
    /// <param name="target">委托目标或字段值</param>
    /// <param name="context">插件装载上下文</param>
    /// <param name="depth">最多读取的字段层数</param>
    /// <param name="visited">已访问对象集合</param>
    /// <param name="budget">剩余访问节点预算</param>
    /// <returns>确认引用指定上下文时返回真</returns>
    private static bool TargetGraphReferencesContext(object? target, AssemblyLoadContext context, int depth,
        HashSet<object> visited, ref int budget)
    {
        if (target is null)
        {
            return false;
        }

        if (target is Delegate callback)
        {
            foreach (var handler in callback.GetInvocationList())
            {
                if (--budget < 0)
                {
                    return false;
                }

                if (handler.Target is { } nested
                    && TargetGraphReferencesContext(nested, context, depth - 1, visited, ref budget))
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

        if (ReferencesContext(target, context))
        {
            return true;
        }

        if (depth <= 0 || target is Type or Assembly or MemberInfo)
        {
            return false;
        }

        var type = target.GetType();
        if (type.IsPrimitive || type.IsEnum
            || target is string or decimal or DateTime or DateTimeOffset or TimeSpan or Guid)
        {
            return false;
        }

        if (--budget < 0)
        {
            return false;
        }

        if (target is Array array)
        {
            var elementType = type.GetElementType();
            if (elementType is not null && (elementType.IsPrimitive || elementType.IsEnum || elementType == typeof(string)))
            {
                return false;
            }

            foreach (var item in array)
            {
                if (item is not null && TargetGraphReferencesContext(item, context, depth - 1, visited, ref budget))
                {
                    return true;
                }
            }

            return false;
        }

        if (!type.IsValueType && !visited.Add(target))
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
            return false;
        }

        foreach (var field in fields)
        {
            object? child;
            try
            {
                child = field.GetValue(target);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                continue;
            }

            if (child is not null && TargetGraphReferencesContext(child, context, depth - 1, visited, ref budget))
            {
                return true;
            }
        }

        return false;
    }
}
