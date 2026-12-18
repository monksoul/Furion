// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Storage;
using Microsoft.Extensions.Logging.Abstractions;

namespace Furion.Plugins.Loading;

/// <summary>
/// 插件程序集装载器
/// </summary>
/// <remarks>
/// 入口类型是程序集里第一个实现 <see cref="IFurionPlugin" /> 的非抽象类型。
/// 没有入口类型时只装载程序集，生命周期由模块承担。
/// 入口构造有时间上限，超时按失败处理，挂死的构造不会拖住宿主启动。
/// 普通失败会卸载本次装载上下文，入口构造超时会保留到宿主重启。
/// </remarks>
internal static class FurionPluginAssemblyLoader
{
    /// <summary>
    /// 流装载程序集到源文件路径的映射
    /// </summary>
    private static readonly ConditionalWeakTable<Assembly, string> s_locations = new();

    /// <summary>
    /// 流装载是否可用
    /// </summary>
    private static readonly bool s_streamLoadAvailable;

    /// <summary>
    /// 初始化程序集位置回调
    /// </summary>
    static FurionPluginAssemblyLoader()
    {
        try
        {
            AssemblyLoadContext.SetAssemblyLocationOverride(static (assembly, location) =>
                s_locations.TryGetValue(assembly, out var path) ? path : location);
            s_streamLoadAvailable = true;
        }
        catch (InvalidOperationException)
        {
            s_streamLoadAvailable = false;
        }
    }

    /// <summary>
    /// 登记流装载程序集的原始路径
    /// </summary>
    /// <param name="assembly">程序集</param>
    /// <param name="path">原始文件路径</param>
    internal static void RegisterLocation(Assembly assembly, string path)
    {
        if (s_streamLoadAvailable)
        {
            s_locations.AddOrUpdate(assembly, path);
        }
    }

    /// <summary>
    /// 装载插件程序集
    /// </summary>
    /// <param name="context">插件装载上下文</param>
    /// <param name="path">程序集路径</param>
    /// <returns>已装载程序集</returns>
    internal static Assembly LoadPluginAssembly(AssemblyLoadContext context, string path)
    {
        if (!s_streamLoadAvailable)
        {
            return context.LoadFromAssemblyPath(path);
        }

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        try
        {
            using var symbols = OpenSymbols(path);
            var assembly = symbols is null ? context.LoadFromStream(stream) : context.LoadFromStream(stream, symbols);
            RegisterLocation(assembly, path);
            return assembly;
        }
        catch (BadImageFormatException)
        {
            using var fallback = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            var assembly = context.LoadFromStream(fallback);
            RegisterLocation(assembly, path);
            return assembly;
        }
    }

    /// <summary>
    /// 从安装目录装载插件
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="installPath">插件安装目录</param>
    /// <param name="entryFile">入口程序集文件名</param>
    /// <param name="activationTimeout">入口构造限时，空使用默认启动限时</param>
    /// <param name="logger">装载日志记录器，空时不记录</param>
    /// <param name="timeProvider">限时时钟，空使用系统时钟</param>
    /// <param name="mount">插件端点挂载槽位，默认 <see cref="FurionPluginMountSlot.Plugin" /></param>
    /// <param name="routePrefix">统一路由前缀，默认 /furion</param>
    /// <param name="hostAssemblies">宿主提供的程序集简单名清单，默认空</param>
    /// <returns>装载上下文、程序集、入口类型与实例，无入口类型时后两项为空</returns>
    /// <exception cref="ArgumentNullException">插件标识、安装目录或入口文件名为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识、安装目录或入口文件名为空或只含空白，或入口路径越出安装目录时抛出</exception>
    /// <exception cref="FileNotFoundException">入口程序集缺失时抛出</exception>
    /// <exception cref="FurionPluginActivationAttemptException">装载或入口构造失败时抛出，原始异常在内层</exception>
    internal static (AssemblyLoadContext LoadContext, Assembly Assembly, Type? PluginType, IFurionPlugin? Instance) Load(
        string pluginId, string installPath, string entryFile, TimeSpan? activationTimeout = null,
        ILogger? logger = null, TimeProvider? timeProvider = null,
        FurionPluginMountSlot mount = FurionPluginMountSlot.Plugin, string routePrefix = FurionDefaults.RoutePrefix,
        IReadOnlyCollection<string>? hostAssemblies = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(installPath);
        ArgumentException.ThrowIfNullOrWhiteSpace(entryFile);
        var installRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(installPath));
        var entryPath = Path.GetFullPath(Path.Combine(installRoot,
            entryFile.Replace('\\', Path.DirectorySeparatorChar).Replace('/', Path.DirectorySeparatorChar)));
        if (!FurionPluginPaths.IsWithin(installRoot, entryPath))
        {
            throw new ArgumentException($"Plugin entry '{entryFile}' escapes the plugin install directory.",
                nameof(entryFile));
        }

        if (!File.Exists(entryPath))
        {
            throw new FileNotFoundException($"Plugin entry assembly was not found at {entryPath}.", entryPath);
        }

        if (!s_streamLoadAvailable)
        {
            logger?.LogWarning("Plugin assemblies load from disk because the process-level assembly location override is already configured elsewhere. Managed plugin DLLs stay mapped until the load context is reclaimed.");
        }

        var loadContext = new FurionPluginLoadContext(pluginId, entryPath, mount, routePrefix, hostAssemblies);
        try
        {
            var assembly = LoadPluginAssembly(loadContext, entryPath);

            FurionSharedContracts.Preload(pluginId, Path.GetDirectoryName(entryPath)!);
            loadContext.PreloadRazorAssemblies();
            var pluginType = ScanPluginType(assembly, pluginId).FirstOrDefault(static type =>
                !type.IsAbstract && typeof(IFurionPlugin).IsAssignableFrom(type));
            var instance = pluginType is null
                ? null
                : CreateBoundedPluginInstance(pluginType, pluginId, activationTimeout, logger, timeProvider);
            return (loadContext, assembly, pluginType, instance);
        }
        catch (Exception ex)
        {
            var loadContextReference = new WeakReference<AssemblyLoadContext>(loadContext);
            var unloadDeferred = IsWatchdogTimeout(ex);
            if (!unloadDeferred)
            {
                loadContext.Unload();
            }

            throw new FurionPluginActivationAttemptException(loadContextReference, ex, unloadDeferred);
        }
    }

    /// <summary>
    /// 扫描程序集里可用的类型
    /// </summary>
    /// <param name="assembly">插件程序集</param>
    /// <param name="pluginId">插件标识</param>
    /// <returns>可读取的类型，读取失败的条目被跳过</returns>
    /// <exception cref="FurionPluginOperationException">类型加载失败且没有任何可读取类型时抛出</exception>
    private static Type[] ScanPluginType(Assembly assembly, string pluginId)
    {
        try
        {
            return assembly.GetTypes();
        }
        catch (ReflectionTypeLoadException exception)
        {
            var loaded = exception.Types.Where(static type => type is not null).Select(static type => type!).ToArray();
            return loaded.Length == 0
                ? throw FurionPluginOperationException.AssemblyLoadFailed(pluginId,
                    exception.LoaderExceptions.FirstOrDefault()?.Message ?? exception.Message)
                : loaded;
        }
    }

    /// <summary>
    /// 在激活看门狗限时内创建插件入口实例
    /// </summary>
    /// <remarks>
    /// 限时内未完成则放弃并按超时失败处理。
    /// 入口构造自身抛出的异常原样向上传播。
    /// </remarks>
    /// <param name="pluginType">插件入口类型</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="activationTimeout">入口构造限时，空使用默认启动限时</param>
    /// <param name="logger">装载日志记录器，空时不记录</param>
    /// <param name="timeProvider">限时时钟，空使用系统时钟</param>
    /// <returns>插件入口实例</returns>
    /// <exception cref="FurionPluginOperationException">入口构造超过限时时抛出</exception>
    private static IFurionPlugin CreateBoundedPluginInstance(Type pluginType, string pluginId,
        TimeSpan? activationTimeout, ILogger? logger, TimeProvider? timeProvider)
    {
        var call = new FurionPluginGuardCall(pluginId, FurionDefaults.WatchdogActivationPhase,
            activationTimeout ?? FurionDefaults.PluginStartupTimeout, logger ?? NullLogger.Instance,
            timeProvider ?? TimeProvider.System);
        IFurionPlugin? instance = null;
        var outcome = FurionPluginWatchdog.GuardBlocking(() => instance = CreatePluginInstance(pluginType), call);
        if (outcome.Status == FurionPluginGuardStatus.Completed && instance is not null)
        {
            return instance;
        }

        throw outcome.Exception ?? FurionPluginOperationException.WatchdogTimeout(pluginId,
            FurionDefaults.WatchdogActivationPhase,
            call.Timeout);
    }

    /// <summary>
    /// 判断异常链里是否有看门狗超时
    /// </summary>
    /// <param name="exception">待检查异常</param>
    /// <returns>异常链含看门狗超时时返回真</returns>
    internal static bool IsWatchdogTimeout(Exception exception)
    {
        for (var current = exception; current is not null; current = current.InnerException)
        {
            if (current is FurionPluginOperationException { Code: FurionDefaults.WatchdogTimeoutCode })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 创建插件入口实例
    /// </summary>
    /// <remarks>
    /// 构造函数抛出的原始异常原样向上传播。
    /// </remarks>
    /// <param name="pluginType">插件入口类型</param>
    /// <returns>插件入口实例</returns>
    private static IFurionPlugin CreatePluginInstance(Type pluginType)
    {
        try
        {
            return (IFurionPlugin)Activator.CreateInstance(pluginType)!;
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            ExceptionDispatchInfo.Capture(ex.InnerException).Throw();
            throw;
        }
    }

    /// <summary>
    /// 打开相邻符号文件
    /// </summary>
    /// <param name="assemblyPath">程序集路径</param>
    /// <returns>符号流，没有符号文件时为空</returns>
    private static FileStream? OpenSymbols(string assemblyPath)
    {
        var symbolsPath = Path.ChangeExtension(assemblyPath, ".pdb");
        if (!File.Exists(symbolsPath))
        {
            return null;
        }

        try
        {
            return new FileStream(symbolsPath, FileMode.Open, FileAccess.Read, FileShare.Read);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
