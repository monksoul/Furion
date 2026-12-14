// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;

namespace Furion.Plugins.Runtime;

/// <summary>
/// 进程内插件装载、启动、停止与卸载的宿主
/// </summary>
internal sealed partial class FurionPluginRuntimeHost
{
    /// <summary>
    /// 单插件运行时快照
    /// </summary>
    /// <remarks>
    /// 装载上下文回收后插件类型才能释放。
    /// 入口实例、模块实例、资源集合与事件总线视图由运行时宿主释放，持有者不要自行释放。
    /// </remarks>
    /// <param name="loadContext">装载上下文</param>
    /// <param name="assembly">插件程序集</param>
    /// <param name="instance">插件实例，无入口类型时为空</param>
    /// <param name="pluginType">插件入口类型，无入口类型时为空</param>
    /// <param name="resources">受管可释放资源集合</param>
    /// <param name="manifest">插件清单</param>
    /// <param name="eventBus">绑定本插件归属的事件总线视图</param>
    /// <param name="moduleLoggerFactory">模块使用的插件本地日志工厂，可为空</param>
    private sealed class FurionPluginRuntime(
        AssemblyLoadContext loadContext,
        Assembly assembly,
        IFurionPlugin? instance,
        Type? pluginType,
        FurionPluginResourceLedger resources,
        FurionPluginManifest manifest,
        FurionOwnedEventBus eventBus,
        ILoggerFactory? moduleLoggerFactory)
    {
        /// <summary>
        /// 插件装载上下文
        /// </summary>
        public AssemblyLoadContext LoadContext { get; } = loadContext;

        /// <summary>
        /// 插件入口程序集
        /// </summary>
        public Assembly Assembly { get; } = assembly;

        /// <summary>
        /// 插件入口实例，无入口类型时为空
        /// </summary>
        public IFurionPlugin? Instance { get; } = instance;

        /// <summary>
        /// 插件入口类型，无入口类型时为空
        /// </summary>
        public Type? PluginType { get; } = pluginType;

        /// <summary>
        /// 启动插件入口
        /// </summary>
        /// <param name="context">插件上下文</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>启动任务</returns>
        public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken) =>
            Instance?.StartAsync(context, cancellationToken) ?? Task.CompletedTask;

        /// <summary>
        /// 停止插件入口
        /// </summary>
        /// <param name="context">插件上下文</param>
        /// <param name="cancellationToken">取消令牌</param>
        /// <returns>停止任务</returns>
        public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken) =>
            Instance?.StopAsync(context, cancellationToken) ?? Task.CompletedTask;

        /// <summary>
        /// 插件受管资源
        /// </summary>
        public FurionPluginResourceLedger Resources { get; } = resources;

        /// <summary>
        /// 插件清单
        /// </summary>
        public FurionPluginManifest Manifest { get; } = manifest;

        /// <summary>
        /// 绑定本插件归属的事件总线视图
        /// </summary>
        public FurionOwnedEventBus EventBus { get; } = eventBus;

        /// <summary>
        /// 模块使用的插件本地日志工厂
        /// </summary>
        /// <remarks>
        /// 模块与入口释放后由运行时释放。
        /// </remarks>
        public ILoggerFactory? ModuleLoggerFactory { get; } = moduleLoggerFactory;

        /// <summary>
        /// 插件模块实例，按装配顺序排列
        /// </summary>
        /// <remarks>
        /// 未绑定时为空数组。
        /// </remarks>
        public IReadOnlyList<IFurionModule> Modules => _modules ?? [];

        /// <summary>
        /// 插件模块实例存储
        /// </summary>
        private IFurionModule[]? _modules;

        /// <summary>
        /// 绑定插件模块实例
        /// </summary>
        /// <param name="modules">模块实例，按装配顺序排列</param>
        /// <exception cref="ArgumentNullException">模块清单为空时抛出</exception>
        /// <exception cref="InvalidOperationException">重复绑定时抛出</exception>
        public void AttachModules(IReadOnlyList<IFurionModule> modules)
        {
            ArgumentNullException.ThrowIfNull(modules);
            if (_modules is not null)
            {
                throw new InvalidOperationException("Plugin modules were already attached to this runtime.");
            }

            _modules = [.. modules];
        }
    }
}
