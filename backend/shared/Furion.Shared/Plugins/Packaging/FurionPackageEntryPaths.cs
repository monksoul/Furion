// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Packaging;

/// <summary>
/// 插件包入口程序集在包内的物理路径裁决器
/// </summary>
/// <remarks>
/// 入口程序集可能扁平安放，也可能在 lib/{tfm}/ 分层目录。
/// 同一组输入总是得到同一物理路径，裁决不访问文件系统。
/// </remarks>
internal static class FurionPackageEntryPaths
{
    /// <summary>
    /// 分层布局目录名
    /// </summary>
    internal const string LayoutRootName = "lib";

    /// <summary>
    /// 解析入口程序集在包内的全部物理路径
    /// </summary>
    /// <remarks>
    /// 条目名比较不区分大小写，大小写不一致时返回包内实际写法。
    /// 结果按相对路径排序。
    /// </remarks>
    /// <param name="entries">包内全部相对路径，正斜杠分隔</param>
    /// <param name="entry">清单声明的入口程序集相对路径</param>
    /// <param name="targetFrameworks">清单声明的目标框架表，空时接受任意分层目录</param>
    /// <returns>物理路径集合，未声明或未命中时为空</returns>
    /// <exception cref="ArgumentNullException">包内相对路径集合为空时抛出</exception>
    public static IReadOnlyList<string> Resolve(IEnumerable<string> entries, string? entry, IReadOnlyList<string>? targetFrameworks)
    {
        ArgumentNullException.ThrowIfNull(entries);
        var result = new SortedSet<string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(entry))
        {
            return [.. result];
        }

        var available = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in entries)
        {
            if (!string.IsNullOrWhiteSpace(item))
            {
                available.Add(item.Replace('\\', '/'));
            }
        }

        var declaredFrameworks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (targetFrameworks is not null)
        {
            foreach (var framework in targetFrameworks)
            {
                if (!string.IsNullOrWhiteSpace(framework))
                {
                    declaredFrameworks.Add(framework);
                }
            }
        }

        var normalizedEntry = entry.Replace('\\', '/');
        if (available.TryGetValue(normalizedEntry, out var flat))
        {
            result.Add(flat);
        }

        foreach (var name in available)
        {
            var parts = name.Split('/');
            if (parts.Length < 3
                || !string.Equals(parts[0], LayoutRootName, StringComparison.Ordinal)
                || (declaredFrameworks.Count > 0 && !declaredFrameworks.Contains(parts[1])))
            {
                continue;
            }

            if (string.Equals(string.Join('/', parts[2..]), normalizedEntry, StringComparison.OrdinalIgnoreCase))
            {
                result.Add(name);
            }
        }

        return [.. result];
    }
}
