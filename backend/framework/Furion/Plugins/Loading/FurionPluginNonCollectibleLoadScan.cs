// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Collections;

namespace Furion.Plugins.Loading;

/// <summary>
/// 查找装载上下文之外的程序集副本
/// </summary>
/// <remarks>
/// 插件程序集只应从插件目录进入可回收装载上下文。
/// 本类只做只读发现，不改写运行时表。
/// </remarks>
internal static class FurionPluginNonCollectibleLoadScan
{
    /// <summary>
    /// 装载上下文不是可回收上下文
    /// </summary>
    internal const string NonCollectibleContextKind = "non-collectible-context";

    /// <summary>
    /// 程序集被 <c>Assembly.LoadFile</c> 装载过
    /// </summary>
    internal const string LoadFileKind = "assembly-load-file";

    /// <summary>
    /// 程序集在另一个不可回收上下文里有副本
    /// </summary>
    internal const string NonCollectibleCopyKind = "non-collectible-copy";

    /// <summary>
    /// 同时发现的条数上限，8
    /// </summary>
    internal const int MaxFindings = 8;

    /// <summary>
    /// <c>Assembly.s_loadfile</c> 字段，首次使用时解析
    /// </summary>
    private static readonly Lazy<FieldInfo?> s_loadFileCacheField =
        new(static () => typeof(Assembly).GetField("s_loadfile", BindingFlags.Static | BindingFlags.NonPublic));

    /// <summary>
    /// 查找装载上下文之外的程序集副本
    /// </summary>
    /// <param name="loadContext">插件装载上下文</param>
    /// <returns>发现清单，没有命中时为空</returns>
    /// <exception cref="ArgumentNullException">装载上下文为空时抛出</exception>
    internal static IReadOnlyList<NonCollectibleLoadFinding> Find(AssemblyLoadContext loadContext)
    {
        ArgumentNullException.ThrowIfNull(loadContext);

        var findings = new List<NonCollectibleLoadFinding>();
        if (!loadContext.IsCollectible)
        {
            findings.Add(new NonCollectibleLoadFinding(NonCollectibleContextKind, loadContext.Name ?? string.Empty, string.Empty, string.Empty));
        }

        var ownedNames = new HashSet<string>(StringComparer.Ordinal);
        var directories = new HashSet<string>(StringComparer.Ordinal);
        foreach (var assembly in loadContext.Assemblies)
        {
            if (assembly.GetName().Name is { } name)
            {
                ownedNames.Add(name);
            }

            if (LocationOf(assembly) is { } location && Path.GetDirectoryName(location) is { Length: > 0 } directory)
            {
                directories.Add(directory);
            }
        }

        if (directories.Count == 0)
        {
            return findings;
        }

        if (findings.Count >= MaxFindings)
        {
            return findings;
        }

        CollectLoadFileCopies(findings, directories);
        if (findings.Count < MaxFindings)
        {
            CollectNonCollectibleCopies(findings, loadContext, ownedNames, directories);
        }

        return findings;
    }

    /// <summary>
    /// 收集 <c>Assembly.LoadFile</c> 缓存里落在插件目录下的文件
    /// </summary>
    /// <param name="findings">发现清单</param>
    /// <param name="directories">插件程序集目录</param>
    private static void CollectLoadFileCopies(List<NonCollectibleLoadFinding> findings, HashSet<string> directories)
    {
        var field = s_loadFileCacheField.Value;
        if (field is null)
        {
            return;
        }

        IDictionary? cache;
        try
        {
            cache = field.GetValue(null) as IDictionary;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return;
        }

        if (cache is null)
        {
            return;
        }

        try
        {
            foreach (DictionaryEntry entry in cache)
            {
                if (entry.Key is not string path || !IsUnderAnyDirectory(path, directories))
                {
                    continue;
                }

                findings.Add(new NonCollectibleLoadFinding(LoadFileKind, path, (entry.Value as Assembly)?.GetName().Name ?? string.Empty, path));
                if (findings.Count >= MaxFindings)
                {
                    return;
                }
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
        }
    }

    /// <summary>
    /// 收集其他不可回收上下文里落在插件目录下的同名副本
    /// </summary>
    /// <param name="findings">发现清单</param>
    /// <param name="loadContext">插件装载上下文</param>
    /// <param name="ownedNames">插件自己的程序集简单名</param>
    /// <param name="directories">插件程序集目录</param>
    private static void CollectNonCollectibleCopies(
        List<NonCollectibleLoadFinding> findings,
        AssemblyLoadContext loadContext,
        HashSet<string> ownedNames,
        HashSet<string> directories)
    {
        AssemblyLoadContext[] contexts;
        try
        {
            contexts = [.. AssemblyLoadContext.All];
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return;
        }

        foreach (var context in contexts)
        {
            if (ReferenceEquals(context, loadContext) || context.IsCollectible)
            {
                continue;
            }

            Assembly[] assemblies;
            try
            {
                assemblies = [.. context.Assemblies];
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                continue;
            }

            foreach (var assembly in assemblies)
            {
                if (assembly.GetName().Name is not { } name || !ownedNames.Contains(name))
                {
                    continue;
                }

                if (LocationOf(assembly) is not { } location || !IsUnderAnyDirectory(location, directories))
                {
                    continue;
                }

                findings.Add(new NonCollectibleLoadFinding(NonCollectibleCopyKind, context.Name ?? string.Empty, name, location));
                if (findings.Count >= MaxFindings)
                {
                    return;
                }
            }
        }
    }

    /// <summary>
    /// 读取程序集文件路径
    /// </summary>
    /// <remarks>
    /// 动态程序集与没有文件路径的程序集返回空。
    /// </remarks>
    /// <param name="assembly">程序集</param>
    /// <returns>文件路径，取不到时为空</returns>
    private static string? LocationOf(Assembly assembly)
    {
        try
        {
            if (assembly.IsDynamic)
            {
                return null;
            }

            var location = assembly.Location;
            return location is { Length: > 0 } ? location : null;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    /// <summary>
    /// 判断路径是否落在任一目录下
    /// </summary>
    /// <param name="path">待判断路径</param>
    /// <param name="directories">目录集合</param>
    /// <returns>落在任一目录下返回真</returns>
    private static bool IsUnderAnyDirectory(string path, HashSet<string> directories)
    {
        foreach (var directory in directories)
        {
            string relative;
            try
            {
                relative = Path.GetRelativePath(directory, path);
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                continue;
            }

            if (relative.Length > 0
                && !Path.IsPathRooted(relative)
                && !string.Equals(relative, "..", StringComparison.Ordinal)
                && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal)
                && !relative.StartsWith(".." + Path.AltDirectorySeparatorChar, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>
/// 装载上下文之外的一处程序集副本
/// </summary>
/// <param name="Kind">发现类别，取 <see cref="FurionPluginNonCollectibleLoadScan" /> 的类别常量</param>
/// <param name="ContextName">不可回收上下文名或文件路径</param>
/// <param name="AssemblyName">程序集简单名</param>
/// <param name="Location">程序集文件路径</param>
internal readonly record struct NonCollectibleLoadFinding(string Kind, string ContextName, string AssemblyName, string Location);
