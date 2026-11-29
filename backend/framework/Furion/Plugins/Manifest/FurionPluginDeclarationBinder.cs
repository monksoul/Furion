// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;

namespace Furion.Plugins.Manifest;

/// <summary>
/// 插件声明绑定器
/// </summary>
/// <remarks>
/// 把实现事件处理器接口的类型自动订阅到事件总线。
/// 插件卸载时成组退订。
/// </remarks>
internal static class FurionPluginDeclarationBinder
{
    /// <summary>
    /// 事件总线带归属订阅的泛型方法
    /// </summary>
    private static readonly MethodInfo s_subscribeMethod = typeof(FurionEventBus)
        .GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
        .Single(static method => method.Name == nameof(FurionEventBus.SubscribeForPlugin) && method.IsGenericMethodDefinition);

    /// <summary>
    /// 创建事件处理器发现声明
    /// </summary>
    /// <param name="services">宿主根服务提供器</param>
    /// <param name="eventBus">事件总线</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="resourcesResolver">插件资源集合解析委托，默认空，为空时不托管释放</param>
    /// <param name="activationViewResolver">激活受限视图解析委托，默认空，空时用宿主根激活</param>
    /// <returns>能力发现声明</returns>
    /// <exception cref="ArgumentNullException">服务提供器、事件总线或日志记录器为空时抛出</exception>
    public static FurionDiscoveryDeclaration CreateEventHandlerDeclaration(IServiceProvider services, IFurionEventBus eventBus, ILogger logger, Func<string, IFurionPluginResourceLedger?>? resourcesResolver = null, Func<string, IServiceProvider>? activationViewResolver = null)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(eventBus);
        ArgumentNullException.ThrowIfNull(logger);
        return new FurionDiscoveryDeclaration(FurionDiscoveryFamilyNames.EventHandler, match => LoadEventHandler(match, services, eventBus, logger, resourcesResolver, activationViewResolver), contractType: typeof(IFurionEventHandler<>), namingMany: match => [.. FurionDiscoveryRecordFactory.GetHandlerInterfaces(match.Type).Select(handlerInterface => (FurionDiscoveryFamilyNames.EventHandler, handlerInterface.GetGenericArguments()[0].FullName))], activatesPluginAtLoad: true);
    }

    /// <summary>
    /// 装载单个事件处理器类型
    /// </summary>
    /// <param name="match">发现命中</param>
    /// <param name="services">宿主根服务提供器</param>
    /// <param name="eventBus">事件总线</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="resourcesResolver">插件资源集合解析委托，默认空，为空时不托管释放</param>
    /// <param name="activationViewResolver">激活受限视图解析委托，默认空，空时用宿主根激活</param>
    /// <returns>退订句柄，无事件契约时为空</returns>
    /// <exception cref="InvalidOperationException">处理器实例化失败时抛出</exception>
    private static IFurionDiscoveryLoadHandle? LoadEventHandler(FurionDiscoveryMatch match, IServiceProvider services, IFurionEventBus eventBus, ILogger logger, Func<string, IFurionPluginResourceLedger?>? resourcesResolver = null, Func<string, IServiceProvider>? activationViewResolver = null)
    {
        var type = match.Type;
        var handlerInterfaces = FurionDiscoveryRecordFactory.GetHandlerInterfaces(type);
        if (handlerInterfaces.Count == 0)
        {
            return null;
        }

        var activationServices = activationViewResolver?.Invoke(match.Source.PluginId) ?? services;
        var instance = ActivatorUtilities.CreateInstance(activationServices, type);

        TrackHandlerResources(resourcesResolver, match.Source.PluginId, instance);
        var subscriptions = new List<IDisposable>(handlerInterfaces.Count);
        foreach (var handlerInterface in handlerInterfaces)
        {
            var eventType = handlerInterface.GetGenericArguments()[0];
            var adapterType = typeof(FurionEventHandlerAdapter<>).MakeGenericType(eventType);
            var adapter = (IFurionEventHandlerAdapter)Activator.CreateInstance(adapterType, instance)!;
            var typedHandler = adapter.CreateHandler();
            if (s_subscribeMethod.MakeGenericMethod(eventType).Invoke(eventBus, [typedHandler, match.Source.PluginId, match.Source.Assembly, null]) is IDisposable subscription)
            {
                subscriptions.Add(subscription);
            }

            logger.LogDebug("Event handler type '{Type}' of plugin '{PluginId}' subscribed to event '{Event}'.", type.FullName, match.Source.PluginId, eventType.Name);
        }

        return new FurionEventHandlerRegistration(subscriptions);
    }

    /// <summary>
    /// 把可释放的处理器实例登记到插件资源集合
    /// </summary>
    /// <param name="resourcesResolver">资源集合解析委托</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="instance">处理器实例</param>
    private static void TrackHandlerResources(Func<string, IFurionPluginResourceLedger?>? resourcesResolver, string pluginId, object instance)
    {
        if (resourcesResolver?.Invoke(pluginId) is not { } resources)
        {
            return;
        }

        resources.Register(instance);
    }
}
