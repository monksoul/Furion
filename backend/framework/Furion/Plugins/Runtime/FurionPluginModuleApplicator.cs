// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;
using Furion.Plugins.Registry;

namespace Furion.Plugins.Runtime;

/// <summary>
/// 插件模块应用期装配
/// </summary>
/// <remarks>
/// 所有模块共用一份启动预算。
/// 预算耗尽后剩余模块只得到 1 个计时单位，超时即失败。
/// </remarks>
internal static class FurionPluginModuleApplicator
{
    /// <summary>
    /// 依次应用模块的 <see cref="IFurionModule.ConfigureApp" /> 回调
    /// </summary>
    /// <param name="modules">模块短名与模块应用期回调</param>
    /// <param name="contextFactory">创建应用期上下文</param>
    /// <param name="budget">整批模块的启动预算</param>
    /// <param name="startTimestamp">预算起算时刻</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="logger">日志记录器</param>
    /// <param name="timeProvider">时钟</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="FurionModuleException">模块回调失败且非看门狗超时时抛出</exception>
    /// <exception cref="FurionPluginOperationException">模块执行超过看门狗限时时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    internal static async Task ApplyAppPhaseAsync(
        IReadOnlyList<(string ModuleName, Action<FurionModuleAppContext> ConfigureApp)> modules,
        Func<FurionModuleAppContext> contextFactory,
        TimeSpan budget,
        long startTimestamp,
        string pluginId,
        ILogger logger,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        foreach (var (moduleName, configureApp) in modules)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var remaining = budget - timeProvider.GetElapsedTime(startTimestamp);
            var slice = remaining > TimeSpan.Zero ? remaining : TimeSpan.FromTicks(1);
            try
            {
                await FurionPluginWatchdog.RunLifecycleAsync(
                    _ => { configureApp(contextFactory()); return Task.CompletedTask; },
                    slice,
                    pluginId,
                    FurionDefaults.WatchdogActivationPhase,
                    logger,
                    timeProvider,
                    cancellationToken).ConfigureAwait(false);
            }
            catch (Exception exception) when (!FurionPluginAssemblyLoader.IsWatchdogTimeout(exception))
            {
                throw FurionModuleException.Failed($"{moduleName} ({pluginId})", nameof(IFurionModule.ConfigureApp), exception);
            }
        }
    }
}
