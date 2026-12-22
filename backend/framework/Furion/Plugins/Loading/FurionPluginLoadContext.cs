// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Storage;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

namespace Furion.Plugins.Loading;

/// <summary>
/// 插件程序集加载上下文
/// </summary>
/// <remarks>
/// 每个插件一个上下文，卸载插件时整个上下文一起回收。
/// 共享契约、宿主程序集与平台程序集回默认上下文，私有依赖按 deps.json 解析到本上下文。
/// 默认上下文回退要求宿主程序集版本不低于插件请求版本。
/// </remarks>
internal sealed class FurionPluginLoadContext : AssemblyLoadContext
{
    /// <summary>
    /// 装载上下文名称前缀
    /// </summary>
    private const string ContextNamePrefix = "furion-plugin-";

    /// <summary>
    /// 插件标识
    /// </summary>
    private readonly string _pluginId;

    /// <summary>
    /// 插件目录
    /// </summary>
    private readonly string _pluginDirectory;

    /// <summary>
    /// 依赖解析器
    /// </summary>
    /// <remarks>
    /// 按 deps.json 解析插件私有托管程序集、卫星程序集和原生库。
    /// </remarks>
    private readonly Lazy<AssemblyDependencyResolver> _resolver;

    /// <summary>
    /// 私有程序集名集合
    /// </summary>
    /// <remarks>
    /// 未声明 deps.json 时为空。
    /// </remarks>
    private readonly Lazy<FrozenSet<string>> _privateAssemblies;

    /// <summary>
    /// 宿主提供的程序集名集合
    /// </summary>
    /// <remarks>
    /// 命中即从默认上下文解析，插件目录里的同名副本不参与装载。
    /// </remarks>
    private readonly FrozenSet<string> _hostAssemblies;

    /// <summary>
    /// 必须共享自默认上下文的程序集名集合
    /// </summary>
    /// <remarks>
    /// 契约、宿主侧程序集与大脑本身从默认上下文共享，插件自带的同名程序集不参与装载。
    /// </remarks>
    private static readonly FrozenSet<string> s_sharedAssemblies = FurionHostAssemblyNames.FrameworkAssemblies;

    /// <summary>
    /// 共享框架程序集名集合
    /// </summary>
    internal static readonly Lazy<FrozenSet<string>> SharedFrameworkAssemblies =
        new(() => FurionHostAssemblyNames.SharedFrameworkAssemblies);

    /// <summary>
    /// 默认上下文已装载程序集按名缓存
    /// </summary>
    private static readonly ConcurrentDictionary<string, Assembly> s_defaultContextCache = new(StringComparer.Ordinal);

    /// <summary>
    /// 解析共享框架根目录
    /// </summary>
    /// <param name="runtimeDirectory">运行时目录</param>
    /// <returns>共享框架根目录，布局不匹配时为空</returns>
    /// <exception cref="ArgumentNullException">运行时目录为空时抛出</exception>
    /// <exception cref="ArgumentException">运行时目录为空或只含空白时抛出</exception>
    internal static string? ResolveSharedFrameworkRoot(string runtimeDirectory) => FurionHostAssemblyNames.ResolveSharedFrameworkRoot(runtimeDirectory);

    /// <summary>
    /// 初始化插件程序集加载上下文
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="entryPath">入口程序集完整路径</param>
    /// <param name="mount">插件端点挂载槽位，默认普通插件槽</param>
    /// <param name="routePrefix">统一路由前缀，默认 /furion</param>
    /// <param name="hostAssemblies">宿主提供的程序集名清单，可带 .dll 扩展名，默认空</param>
    /// <exception cref="ArgumentNullException">插件标识或入口程序集路径为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识或入口程序集路径为空或只含空白时抛出</exception>
    public FurionPluginLoadContext(string pluginId, string entryPath, FurionPluginMountSlot mount = FurionPluginMountSlot.Plugin,
        string routePrefix = FurionDefaults.RoutePrefix, IReadOnlyCollection<string>? hostAssemblies = null) : base(ContextNamePrefix + Guid.NewGuid().ToString("N"),
        isCollectible: true)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(entryPath);
        _pluginId = pluginId;
        _pluginDirectory = Path.GetDirectoryName(entryPath)!;
        _resolver = new Lazy<AssemblyDependencyResolver>(() => new AssemblyDependencyResolver(entryPath));
        _privateAssemblies = new Lazy<FrozenSet<string>>(() => ReadPrivateAssemblyNames(entryPath));
        _hostAssemblies = hostAssemblies is { Count: > 0 }
            ? hostAssemblies.Select(FurionContractNames.TrimDllExtension).ToFrozenSet(StringComparer.OrdinalIgnoreCase)
            : FrozenSet<string>.Empty;
        Mount = mount;
        RoutePrefix = routePrefix;
    }

    /// <summary>
    /// 插件标识
    /// </summary>
    internal string PluginId => _pluginId;

    /// <summary>
    /// 插件端点挂载槽位
    /// </summary>
    /// <remarks>
    /// 装载时固化，决定控制器与页面的路由收编位置。
    /// </remarks>
    internal FurionPluginMountSlot Mount { get; }

    /// <summary>
    /// 统一路由前缀
    /// </summary>
    /// <remarks>
    /// 装载时固化，控制器与页面按这个前缀收编。
    /// </remarks>
    internal string RoutePrefix { get; }

    /// <inheritdoc />
    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName) => TryLoadUnmanagedDll(unmanagedDllName);

    /// <summary>
    /// 探测并装载随插件分发的原生库
    /// </summary>
    /// <remarks>
    /// 未在 deps.json 声明时回退插件目录与 runtimes 目录探测。
    /// </remarks>
    /// <param name="unmanagedDllName">原生库文件名</param>
    /// <returns>原生库句柄，未命中时为零值</returns>
    internal IntPtr TryLoadUnmanagedDll(string unmanagedDllName)
    {
        var resolved = _resolver.Value.ResolveUnmanagedDllToPath(unmanagedDllName);
        return resolved is not null
            ? LoadUnmanagedDllFromPath(resolved)
            : TryLoadFromDirectory(_pluginDirectory, unmanagedDllName, LoadUnmanagedDllFromPath);
    }

    /// <summary>
    /// 在指定目录内探测并装载原生库
    /// </summary>
    /// <remarks>
    /// 单个候选缺失或装载失败时继续。
    /// </remarks>
    /// <param name="directory">插件目录</param>
    /// <param name="unmanagedDllName">原生库文件名</param>
    /// <param name="loader">装载回调，按解析到的路径装载原生库</param>
    /// <returns>原生库句柄，未命中时为零值</returns>
    internal static IntPtr TryLoadFromDirectory(string directory, string unmanagedDllName, Func<string, IntPtr> loader)
    {
        foreach (var candidate in new[]
                 {
                     unmanagedDllName, unmanagedDllName + ".dll", "lib" + unmanagedDllName + ".so",
                     "lib" + unmanagedDllName + ".dylib"
                 })
        {
            foreach (var path in GetUnmanagedProbePaths(directory, candidate))
            {
                if (!File.Exists(path))
                {
                    continue;
                }

                try
                {
                    return loader(path);
                }
                catch (Exception)
                {
                }
            }
        }

        return IntPtr.Zero;
    }

    /// <summary>
    /// 计算原生库探测路径
    /// </summary>
    /// <remarks>
    /// 越出插件目录的候选路径不返回。
    /// 非法路径按越界处理。
    /// </remarks>
    /// <param name="pluginDirectory">插件目录</param>
    /// <param name="unmanagedDllName">原生库文件名</param>
    /// <returns>探测路径清单</returns>
    internal static IReadOnlyList<string> GetUnmanagedProbePaths(string pluginDirectory, string unmanagedDllName)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(pluginDirectory));
        var candidates = new List<string>
        {
            Path.Combine(pluginDirectory, unmanagedDllName),
            Path.Combine(pluginDirectory, "runtimes", RuntimeInformation.RuntimeIdentifier, "native",
                unmanagedDllName)
        };

        var runtimesDirectory = Path.Combine(pluginDirectory, "runtimes");
        if (Directory.Exists(runtimesDirectory))
        {
            foreach (var ridDirectory in Directory.EnumerateDirectories(runtimesDirectory))
            {
                if (!RidMatchesCurrentOs(Path.GetFileName(ridDirectory)))
                {
                    continue;
                }

                candidates.Add(Path.Combine(ridDirectory, "native", unmanagedDllName));
            }
        }

        var paths = new List<string>(candidates.Count);
        foreach (var candidate in candidates)
        {
            if (IsInsideRoot(root, candidate))
            {
                paths.Add(candidate);
            }
        }

        return paths;
    }

    /// <summary>
    /// 判断候选路径是否落在插件目录内
    /// </summary>
    /// <param name="root">插件目录根路径</param>
    /// <param name="candidate">候选路径</param>
    /// <returns>落在插件目录内时返回真</returns>
    private static bool IsInsideRoot(string root, string candidate)
    {
        try
        {
            return FurionPluginPaths.IsWithin(root, Path.GetFullPath(candidate));
        }
        catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException)
        {
            return false;
        }
    }

    /// <summary>
    /// 判断运行时标识目录是否匹配当前操作系统
    /// </summary>
    /// <param name="rid">运行时标识，如 win-x64</param>
    /// <returns>匹配时返回真，未知平台也返回真</returns>
    internal static bool RidMatchesCurrentOs(string rid)
    {
        var separator = rid.IndexOf('-');
        var os = separator > 0 ? rid[..separator] : rid;
        if (OperatingSystem.IsWindows())
        {
            return string.Equals(os, "win", StringComparison.OrdinalIgnoreCase);
        }

        if (OperatingSystem.IsLinux())
        {
            return string.Equals(os, "linux", StringComparison.OrdinalIgnoreCase);
        }

        return !OperatingSystem.IsMacOS() || string.Equals(os, "osx", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 预装载私有程序集中的 Razor 类库
    /// </summary>
    /// <remarks>
    /// 只装载带 Razor 编译项的程序集。
    /// 无视图的依赖按需解析。
    /// </remarks>
    internal void PreloadRazorAssemblies()
    {
        foreach (var name in _privateAssemblies.Value)
        {
            if (FurionHostAssemblyNames.IsFrameworkAssembly(name)
                || FurionSharedContracts.Contains(name)
                || SharedFrameworkAssemblies.Value.Contains(name)
                || _hostAssemblies.Contains(name))
            {
                continue;
            }

            try
            {
                var path = _resolver.Value.ResolveAssemblyToPath(new AssemblyName(name));
                if (path is not null && File.Exists(path) && HasRazorCompiledItems(path))
                {
                    _ = LoadAssemblyFromPath(path);
                }
            }
            catch (Exception exception) when (exception is FileLoadException or BadImageFormatException or IOException
                                                  or ArgumentException)
            {
            }
        }
    }

    /// <summary>
    /// 判断程序集是否包含 Razor 编译项
    /// </summary>
    /// <param name="path">程序集文件路径</param>
    /// <returns>含类型级 Razor 编译项时为真</returns>
    private static bool HasRazorCompiledItems(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var peReader = new PEReader(stream);
            if (!peReader.HasMetadata)
            {
                return false;
            }

            var reader = peReader.GetMetadataReader();
            foreach (var handle in reader.TypeDefinitions)
            {
                var type = reader.GetTypeDefinition(handle);
                foreach (var attributeHandle in type.GetCustomAttributes())
                {
                    var attribute = reader.GetCustomAttribute(attributeHandle);
                    if (attribute.Constructor.Kind == HandleKind.MemberReference)
                    {
                        var member = reader.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
                        if (member.Parent.Kind == HandleKind.TypeReference)
                        {
                            var attributeType = reader.GetTypeReference((TypeReferenceHandle)member.Parent);
                            if (reader.GetString(attributeType.Name) == "RazorCompiledItemAttribute")
                            {
                                return true;
                            }
                        }
                    }
                    else if (attribute.Constructor.Kind == HandleKind.MethodDefinition)
                    {
                        var method = reader.GetMethodDefinition((MethodDefinitionHandle)attribute.Constructor);
                        var attributeType = reader.GetTypeDefinition(method.GetDeclaringType());
                        if (reader.GetString(attributeType.Name) == "RazorCompiledItemAttribute")
                        {
                            return true;
                        }
                    }
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException
                                              or BadImageFormatException)
        {
        }

        return false;
    }

    /// <summary>
    /// 解析插件程序集
    /// </summary>
    /// <param name="assemblyName">程序集名</param>
    /// <returns>解析到的程序集，空时交回默认上下文</returns>
    /// <exception cref="FurionSharedContractException">共享契约缺失或已装载的契约不一致时抛出</exception>
    /// <exception cref="FurionPluginOperationException">宿主未提供声明的宿主程序集、私有依赖缺失或宿主程序集版本过低时抛出</exception>
    /// <exception cref="FileLoadException">默认上下文找到同名文件但装载失败时抛出</exception>
    /// <exception cref="BadImageFormatException">默认上下文找到的同名文件不是合法程序集时抛出</exception>
    protected override Assembly? Load(AssemblyName assemblyName)
    {
        if (assemblyName.ContentType == AssemblyContentType.WindowsRuntime)
        {
            return null;
        }

        if (assemblyName.Name is { } name && _hostAssemblies.Contains(name))
        {
            return ResolveByDefault(assemblyName)
                   ?? throw FurionPluginOperationException.AssemblyLoadFailed(_pluginId,
                       $"{name} (declared host assembly is not available in the host)");
        }

        if (FurionHostAssemblyNames.IsHostProvided(assemblyName.Name) || IsShared(assemblyName))
        {
            return ResolveByDefault(assemblyName);
        }

        if (FurionSharedContracts.Contains(assemblyName.Name!))
        {
            return FurionSharedContracts.Resolve(assemblyName.Name!, _pluginDirectory)
                   ?? throw new FurionSharedContractException(assemblyName.Name!, _pluginId);
        }

        var dependencyPath = _resolver.Value.ResolveAssemblyToPath(assemblyName);
        if (dependencyPath is not null)
        {
            if (!File.Exists(dependencyPath))
            {
                throw FurionPluginOperationException.AssemblyLoadFailed(_pluginId,
                    assemblyName.Name ?? assemblyName.FullName);
            }

            return LoadAssemblyFromPath(dependencyPath);
        }

        if (_privateAssemblies.Value.Contains(assemblyName.Name ?? string.Empty))
        {
            throw FurionPluginOperationException.AssemblyLoadFailed(_pluginId,
                assemblyName.Name ?? assemblyName.FullName);
        }

        return ResolveByDefault(assemblyName);
    }

    /// <summary>
    /// 装载插件私有程序集
    /// </summary>
    /// <param name="path">程序集路径</param>
    /// <returns>已装载程序集</returns>
    private Assembly LoadAssemblyFromPath(string path) => FurionPluginAssemblyLoader.LoadPluginAssembly(this, path);

    /// <summary>
    /// 读取 deps.json 的私有程序集名
    /// </summary>
    /// <param name="entryPath">入口程序集完整路径</param>
    /// <returns>程序集名集合，读不到时为空</returns>
    private static FrozenSet<string> ReadPrivateAssemblyNames(string entryPath)
    {
        var depsPath = Path.ChangeExtension(entryPath, ".deps.json");
        if (!File.Exists(depsPath))
        {
            return [];
        }

        try
        {
            var frameworkName = ReadTargetFrameworkName(entryPath);
            var currentRid = RuntimeInformation.RuntimeIdentifier;
            using var stream = File.OpenRead(depsPath);
            using var document = JsonDocument.Parse(stream);
            if (!document.RootElement.TryGetProperty("targets", out var targets))
            {
                return [];
            }

            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (var target in targets.EnumerateObject())
            {
                if (!IsCurrentTarget(target.Name, frameworkName, currentRid))
                {
                    continue;
                }

                foreach (var library in target.Value.EnumerateObject())
                {
                    if (library.Value.TryGetProperty("runtime", out var runtime)
                        && runtime.ValueKind == JsonValueKind.Object)
                    {
                        AddRuntimeAssemblyNames(runtime, names);
                    }

                    if (!library.Value.TryGetProperty("runtimeTargets", out var runtimeTargets)
                        || runtimeTargets.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    foreach (var asset in runtimeTargets.EnumerateObject())
                    {
                        if (asset.Value.ValueKind != JsonValueKind.Object
                            || !asset.Value.TryGetProperty("rid", out var ridElement)
                            || ridElement.ValueKind != JsonValueKind.String
                            || string.IsNullOrWhiteSpace(ridElement.GetString())
                            || !RidMatchesCurrentOs(ridElement.GetString()!)
                            || !asset.Value.TryGetProperty("assetType", out var assetType)
                            || assetType.ValueKind != JsonValueKind.String
                            || !string.Equals(assetType.GetString(), "runtime", StringComparison.OrdinalIgnoreCase))
                        {
                            continue;
                        }

                        AddRuntimeAssemblyName(asset.Name, names);
                    }
                }
            }

            return names.ToFrozenSet();
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException
                                       or BadImageFormatException or ArgumentException)
        {
            return [];
        }
    }

    /// <summary>
    /// 收集 <c>runtime</c> 条目里的程序集名
    /// </summary>
    /// <param name="runtime"><c>runtime</c> 条目</param>
    /// <param name="names">程序集名集合</param>
    private static void AddRuntimeAssemblyNames(JsonElement runtime, HashSet<string> names)
    {
        foreach (var asset in runtime.EnumerateObject())
        {
            AddRuntimeAssemblyName(asset.Name, names);
        }
    }

    /// <summary>
    /// 从一个路径里收集程序集名
    /// </summary>
    /// <param name="assetPath">文件路径</param>
    /// <param name="names">程序集名集合</param>
    private static void AddRuntimeAssemblyName(string assetPath, HashSet<string> names)
    {
        var fileName = Path.GetFileName(assetPath);
        if (fileName.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
        {
            names.Add(Path.GetFileNameWithoutExtension(fileName));
        }
    }

    /// <summary>
    /// 判断 deps.json 目标是否匹配
    /// </summary>
    /// <param name="targetName">deps.json 目标名</param>
    /// <param name="frameworkName">入口目标框架名，读不到时为空</param>
    /// <param name="currentRid">当前运行平台标识</param>
    /// <returns>接受该目标时返回真</returns>
    private static bool IsCurrentTarget(string targetName, string? frameworkName, string currentRid)
    {
        if (frameworkName is null)
        {
            return true;
        }

        var slash = targetName.IndexOf('/');
        var baseName = slash < 0 ? targetName : targetName[..slash];
        if (!string.Equals(baseName, frameworkName, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return slash < 0 || string.Equals(targetName[(slash + 1)..], currentRid, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 读取入口程序集的目标框架名
    /// </summary>
    /// <param name="entryPath">入口程序集完整路径</param>
    /// <returns>目标框架名，读不到时为空</returns>
    private static string? ReadTargetFrameworkName(string entryPath)
    {
        try
        {
            using var stream = File.OpenRead(entryPath);
            using var pe = new PEReader(stream);
            var metadata = pe.GetMetadataReader();
            foreach (var attributeHandle in metadata.GetAssemblyDefinition().GetCustomAttributes())
            {
                var attribute = metadata.GetCustomAttribute(attributeHandle);
                if (attribute.Constructor.Kind != HandleKind.MemberReference)
                {
                    continue;
                }

                var memberReference = metadata.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
                if (memberReference.Parent.Kind != HandleKind.TypeReference)
                {
                    continue;
                }

                var typeReference = metadata.GetTypeReference((TypeReferenceHandle)memberReference.Parent);
                if (metadata.GetString(typeReference.Name) != "TargetFrameworkAttribute")
                {
                    continue;
                }

                var blob = metadata.GetBlobReader(attribute.Value);
                if (blob.ReadUInt16() != 0x0001)
                {
                    continue;
                }

                return blob.ReadSerializedString();
            }

            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or BadImageFormatException
                                       or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// 按默认上下文探测未声明的程序集
    /// </summary>
    /// <remarks>
    /// 插件未把依赖打进包时按宿主副本运行。
    /// 卫星资源集与文化中性程序集探测不到时为空。
    /// </remarks>
    /// <param name="assemblyName">待解析程序集名</param>
    /// <returns>默认上下文命中的程序集</returns>
    /// <exception cref="FurionPluginOperationException">默认上下文版本低于请求版本时抛出</exception>
    /// <exception cref="FileLoadException">默认上下文找到同名文件但装载失败时抛出</exception>
    /// <exception cref="BadImageFormatException">默认上下文找到的同名文件不是合法程序集时抛出</exception>
    private Assembly? ResolveByDefault(AssemblyName assemblyName)
    {
        if (!string.IsNullOrEmpty(assemblyName.CultureName)
            || assemblyName.Name?.EndsWith(".resources", StringComparison.Ordinal) == true)
        {
            if (FindInDefaultContext(assemblyName.Name!) is { } satellite)
            {
                return satellite;
            }

            var satellitePath = _resolver.Value.ResolveAssemblyToPath(assemblyName);
            if (satellitePath is not null && File.Exists(satellitePath))
            {
                return LoadAssemblyFromPath(satellitePath);
            }

            return null;
        }

        try
        {
            if (FindInDefaultContext(assemblyName.Name!) is { } loaded)
            {
                EnsureCompatibleVersion(assemblyName, loaded);
                return loaded;
            }

            var fallback = Default.LoadFromAssemblyName(assemblyName);
            EnsureCompatibleVersion(assemblyName, fallback);
            return fallback;
        }
        catch (FileNotFoundException)
        {
            return null;
        }
    }

    /// <summary>
    /// 校验默认上下文程序集版本满足插件请求
    /// </summary>
    /// <remarks>
    /// 宿主版本不低于请求版本即满足。
    /// </remarks>
    /// <param name="requested">插件请求的程序集名</param>
    /// <param name="resolved">默认上下文给出的程序集</param>
    /// <exception cref="FurionPluginOperationException">默认上下文版本低于请求版本时抛出</exception>
    private void EnsureCompatibleVersion(AssemblyName requested, Assembly resolved)
    {
        if (requested.Version is not { } requestedVersion
            || resolved.GetName().Version is not { } resolvedVersion
            || resolvedVersion >= requestedVersion)
        {
            return;
        }

        throw FurionPluginOperationException.AssemblyLoadFailed(
            _pluginId,
            $"{requested.Name} (requested {requestedVersion}, host has {resolvedVersion})");
    }

    /// <summary>
    /// 判断程序集是否必须共享自默认上下文
    /// </summary>
    /// <remarks>
    /// 共享契约、共享框架与默认上下文里的框架程序集按名共享。
    /// 清单声明的宿主提供程序集按宿主副本解析，其余第三方程序集只按默认上下文回退命中。
    /// </remarks>
    /// <param name="name">程序集名</param>
    /// <returns>共享时返回真</returns>
    private static bool IsShared(AssemblyName name)
    {
        if (s_sharedAssemblies.Contains(name.Name!))
        {
            return true;
        }

        if (SharedFrameworkAssemblies.Value.Contains(name.Name!))
        {
            return true;
        }

        var loaded = FindInDefaultContext(name.Name!);
        return loaded is not null && IsSharedFrameworkAssemblyPath(loaded.Location);
    }

    /// <summary>
    /// 在默认上下文中按名查找已装载程序集
    /// </summary>
    /// <param name="name">程序集名</param>
    /// <returns>已装载程序集，未装载时为空</returns>
    private static Assembly? FindInDefaultContext(string name)
    {
        if (s_defaultContextCache.TryGetValue(name, out var cached))
        {
            return cached;
        }

        foreach (var assembly in Default.Assemblies)
        {
            if (!string.Equals(assembly.GetName().Name, name, StringComparison.Ordinal))
            {
                continue;
            }

            s_defaultContextCache[name] = assembly;
            return assembly;
        }

        return null;
    }

    /// <summary>
    /// 收集当前运行版本的两个共享框架程序集名
    /// </summary>
    /// <remarks>
    /// 只收当前加载的 .NET 运行时与 ASP.NET Core 共享框架版本目录。
    /// 机器上并存的其他 .NET 版本不参与判定。
    /// </remarks>
    /// <returns>程序集简单名集合</returns>
    internal static FrozenSet<string> CollectCurrentSharedFrameworkAssemblies() => FurionHostAssemblyNames.CollectCurrentSharedFrameworkAssemblies();

    /// <summary>
    /// 收集共享框架程序集名集合
    /// </summary>
    /// <param name="sharedFrameworkRoot">共享框架根目录</param>
    /// <returns>程序集简单名集合</returns>
    internal static FrozenSet<string> CollectSharedFrameworkAssemblies(string sharedFrameworkRoot)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (Directory.Exists(sharedFrameworkRoot))
        {
            foreach (var directory in Directory.EnumerateDirectories(sharedFrameworkRoot))
            {
                foreach (var file in Directory.EnumerateFiles(directory, "*.dll", SearchOption.AllDirectories))
                {
                    names.Add(Path.GetFileNameWithoutExtension(file));
                }
            }
        }

        return names.ToFrozenSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 判断程序集路径是否位于平台面
    /// </summary>
    /// <remarks>
    /// 动态装载程序集和宿主 bin 目录都不属于平台面。
    /// </remarks>
    /// <param name="location">程序集位置</param>
    /// <returns>属于平台面时返回真</returns>
    internal static bool IsSharedFrameworkAssemblyPath(string location) => FurionHostAssemblyNames.IsSharedFrameworkAssemblyPath(location);
}
