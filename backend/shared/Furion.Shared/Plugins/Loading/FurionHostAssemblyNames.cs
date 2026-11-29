// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Storage;
using Assembly = System.Reflection.Assembly;
using RuntimeEnvironment = System.Runtime.InteropServices.RuntimeEnvironment;

namespace Furion.Plugins.Loading;

/// <summary>
/// 宿主与共享框架提供的程序集名称
/// </summary>
/// <remarks>
/// 共享框架程序集、宿主框架程序集和宿主入口程序集由默认上下文提供。
/// </remarks>
internal static class FurionHostAssemblyNames
{
    /// <summary>
    /// 大脑程序集名
    /// </summary>
    internal const string BrainAssemblyName = "Furion";

    /// <summary>
    /// 宿主契约程序集名
    /// </summary>
    internal const string HostingAssemblyName = "Furion.Hosting";

    /// <summary>
    /// 契约程序集名
    /// </summary>
    internal static readonly string AbstractionsAssemblyName = typeof(FurionDefaults).Assembly.GetName().Name!;

    /// <summary>
    /// 宿主框架程序集名
    /// </summary>
    internal static readonly FrozenSet<string> FrameworkAssemblies =
        FrozenSet.ToFrozenSet([BrainAssemblyName, AbstractionsAssemblyName, HostingAssemblyName]);

    /// <summary>
    /// 判断程序集名是否属于宿主框架
    /// </summary>
    /// <param name="name">程序集简单名</param>
    /// <returns>属于宿主框架时为真</returns>
    internal static bool IsFrameworkAssembly(string? name) =>
        !string.IsNullOrWhiteSpace(name) && FrameworkAssemblies.Contains(name);

    /// <summary>
    /// 判断程序集名是否定义宿主机制面
    /// </summary>
    /// <param name="name">程序集简单名</param>
    /// <returns>属于宿主机制面时为真</returns>
    internal static bool IsHostMechanismAssembly(string? name) =>
        string.Equals(name, HostingAssemblyName, StringComparison.Ordinal)
        || string.Equals(name, BrainAssemblyName, StringComparison.Ordinal);

    /// <summary>
    /// 共享框架根目录
    /// </summary>
    private static readonly string? s_sharedFrameworkRoot = ResolveSharedFrameworkRoot(
        RuntimeEnvironment.GetRuntimeDirectory());

    /// <summary>
    /// 共享框架程序集名集合
    /// </summary>
    private static readonly Lazy<FrozenSet<string>> s_sharedFrameworkAssemblies =
        new(CollectCurrentSharedFrameworkAssemblies);

    /// <summary>
    /// 宿主信任平台程序集简单名到文件路径的映射
    /// </summary>
    /// <remarks>
    /// 来自运行时信任平台清单，含共享框架与宿主应用自己的依赖闭包。
    /// </remarks>
    private static readonly Lazy<FrozenDictionary<string, string>> s_trustedPlatformAssemblies =
        new(CollectTrustedPlatformAssemblies);

    /// <summary>
    /// 共享框架根目录
    /// </summary>
    /// <remarks>
    /// 布局不匹配时为空。
    /// </remarks>
    internal static string? SharedFrameworkRoot => s_sharedFrameworkRoot;

    /// <summary>
    /// 当前运行版本两个共享框架的程序集名
    /// </summary>
    internal static FrozenSet<string> SharedFrameworkAssemblies => s_sharedFrameworkAssemblies.Value;

    /// <summary>
    /// 判断程序集名是否由宿主或共享框架提供
    /// </summary>
    /// <param name="name">程序集简单名</param>
    /// <returns>由宿主或共享框架提供时返回真</returns>
    internal static bool IsHostProvided(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        if (FrameworkAssemblies.Contains(name) || s_sharedFrameworkAssemblies.Value.Contains(name))
        {
            return true;
        }

        var entryAssemblyName = Assembly.GetEntryAssembly()?.GetName().Name;
        return string.Equals(entryAssemblyName, name, StringComparison.Ordinal);
    }

    /// <summary>
    /// 判断程序集名是否可由宿主解析
    /// </summary>
    /// <remarks>
    /// 由宿主或共享框架提供，或出现在运行时信任平台清单里。
    /// </remarks>
    /// <param name="name">程序集简单名</param>
    /// <returns>可由宿主解析时返回真</returns>
    internal static bool IsHostAvailable(string? name)
        => !string.IsNullOrWhiteSpace(name)
           && (IsHostProvided(name) || s_trustedPlatformAssemblies.Value.ContainsKey(name));

    /// <summary>
    /// 按宿主副本解析程序集
    /// </summary>
    /// <remarks>
    /// 已装载时直接返回，未装载时按信任平台路径装入默认上下文。
    /// 宿主副本优先于插件自带同名副本。
    /// </remarks>
    /// <param name="name">程序集简单名</param>
    /// <param name="assembly">解析到的程序集，不可解析时为空</param>
    /// <returns>解析到宿主副本时返回真</returns>
    internal static bool TryGetHostAssembly(string? name, out Assembly? assembly)
    {
        assembly = null;
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        foreach (var loaded in AssemblyLoadContext.Default.Assemblies)
        {
            if (string.Equals(loaded.GetName().Name, name, StringComparison.Ordinal))
            {
                assembly = loaded;
                return true;
            }
        }

        if (!s_trustedPlatformAssemblies.Value.TryGetValue(name, out var path))
        {
            return false;
        }

        try
        {
            assembly = AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
            return true;
        }
        catch (Exception exception) when (exception is IOException or BadImageFormatException or FileLoadException)
        {
            return false;
        }
    }

    /// <summary>
    /// 收集运行时信任平台程序集清单
    /// </summary>
    /// <returns>简单名到路径的映射</returns>
    internal static FrozenDictionary<string, string> CollectTrustedPlatformAssemblies()
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") is not string trustedPlatformAssemblies)
        {
            return names.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
        }

        foreach (var path in trustedPlatformAssemblies.Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries))
        {
            var name = Path.GetFileNameWithoutExtension(path);
            if (!string.IsNullOrEmpty(name))
            {
                names.TryAdd(name, path);
            }
        }

        return names.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 解析共享框架根目录
    /// </summary>
    /// <param name="runtimeDirectory">运行时目录</param>
    /// <returns>共享框架根目录，布局不匹配时为空</returns>
    /// <exception cref="ArgumentNullException">运行时目录为 null 时抛出</exception>
    /// <exception cref="ArgumentException">运行时目录为空或只含空白时抛出</exception>
    internal static string? ResolveSharedFrameworkRoot(string runtimeDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runtimeDirectory);
        var fullPath = Path.GetFullPath(runtimeDirectory);
        var frameworkDirectory = new DirectoryInfo(fullPath).Parent;
        var sharedRoot = frameworkDirectory?.Parent;
        if (frameworkDirectory is null || sharedRoot is null)
        {
            return null;
        }

        var name = frameworkDirectory.Name;
        return name.StartsWith("Microsoft.", StringComparison.OrdinalIgnoreCase) &&
               name.EndsWith(".App", StringComparison.OrdinalIgnoreCase)
            ? sharedRoot.FullName
            : null;
    }

    /// <summary>
    /// 收集当前运行版本两个共享框架的程序集名
    /// </summary>
    /// <remarks>
    /// 只收当前加载的 Microsoft.NETCore.App 与 Microsoft.AspNetCore.App 版本目录。
    /// 机器上并存的其他 .NET 版本不参与判定。
    /// </remarks>
    /// <returns>程序集简单名集合</returns>
    internal static FrozenSet<string> CollectCurrentSharedFrameworkAssemblies()
    {
        if (s_sharedFrameworkRoot is null)
        {
            return [];
        }

        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var runtimeDirectory = RuntimeEnvironment.GetRuntimeDirectory();
        CollectDirectory(runtimeDirectory, names);
        var aspNetCoreDirectory = ResolveAspNetCoreFrameworkDirectory(runtimeDirectory);
        if (!string.IsNullOrEmpty(aspNetCoreDirectory))
        {
            CollectDirectory(aspNetCoreDirectory, names);
        }

        return names.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 解析 ASP.NET Core 框架目录
    /// </summary>
    /// <remarks>
    /// 只装运行时未装 ASP.NET Core 的机器上返回空。
    /// </remarks>
    /// <param name="runtimeDirectory">运行时目录</param>
    /// <returns>共享框架目录，不存在时为空</returns>
    /// <exception cref="ArgumentNullException">运行时目录为 null 时抛出</exception>
    /// <exception cref="ArgumentException">运行时目录为空或只含空白时抛出</exception>
    internal static string? ResolveAspNetCoreFrameworkDirectory(string runtimeDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(runtimeDirectory);
        var frameworkDirectory = new DirectoryInfo(Path.GetFullPath(runtimeDirectory));
        var sharedRoot = frameworkDirectory.Parent?.Parent;
        if (sharedRoot is null)
        {
            return null;
        }

        var candidate = Path.Combine(sharedRoot.FullName, "Microsoft.AspNetCore.App", frameworkDirectory.Name);
        return Directory.Exists(candidate) ? candidate : null;
    }

    /// <summary>
    /// 判断程序集路径是否位于平台面
    /// </summary>
    /// <remarks>
    /// 动态装载程序集和宿主 bin 目录都不属于平台面。
    /// </remarks>
    /// <param name="location">程序集位置</param>
    /// <returns>属于平台面时返回真</returns>
    internal static bool IsSharedFrameworkAssemblyPath(string location)
    {
        if (string.IsNullOrEmpty(location))
        {
            return false;
        }

        return s_sharedFrameworkRoot is not null && FurionPluginPaths.IsWithin(s_sharedFrameworkRoot, location);
    }

    /// <summary>
    /// 收集目录下全部 dll 的程序集简单名
    /// </summary>
    /// <param name="directory">目录</param>
    /// <param name="names">接收程序集名的集合</param>
    private static void CollectDirectory(string directory, HashSet<string> names)
    {
        if (!Directory.Exists(directory))
        {
            return;
        }

        foreach (var file in Directory.EnumerateFiles(directory, "*.dll", SearchOption.TopDirectoryOnly))
        {
            names.Add(Path.GetFileNameWithoutExtension(file));
        }
    }
}
