// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Plugins.Runtime;

/// <summary>
/// 插件装载宿主，把插件装进宿主进程
/// </summary>
/// <remarks>
/// 提供装载、启动、停止和卸载插件的入口。
/// 由宿主运行时实现，插件代码不用实现。
/// </remarks>
internal interface IFurionPluginHost
{
    /// <summary>
    /// 装载并启动插件
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <param name="cancellationToken">取消令牌</param>
    Task ActivateAsync(FurionPluginRecord record, CancellationToken cancellationToken);

    /// <summary>
    /// 按开发模式装载并启动插件
    /// </summary>
    /// <remarks>
    /// 直接从插件构建输出目录装载，PDB 断点可命中，随宿主进程结束。
    /// </remarks>
    /// <param name="record">插件记录</param>
    /// <param name="cancellationToken">取消令牌</param>
    Task ActivateDeveloperAsync(FurionPluginRecord record, CancellationToken cancellationToken);

    /// <summary>
    /// 停止并卸载插件
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <param name="reason">退役缘由，区分禁用与卸载，默认禁用</param>
    /// <param name="cancellationToken">取消令牌</param>
    Task DeactivateAsync(FurionPluginRecord record, FurionDiscoveryRetireReason reason = FurionDiscoveryRetireReason.Disabled, CancellationToken cancellationToken = default);

    /// <summary>
    /// 设置暂停变更门的委托
    /// </summary>
    /// <remarks>
    /// 宿主在停用等待在途请求期间调用。
    /// 不在注册中心门内调用时忽略。
    /// </remarks>
    /// <param name="pauseChangeGate">暂停变更门并返回恢复作用域的委托</param>
    void SetChangeGatePause(Func<CancellationToken, ValueTask<IAsyncDisposable>> pauseChangeGate)
    {
    }

    /// <summary>
    /// 获取插件已装载的程序集
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>程序集，未装载时为空</returns>
    Assembly? GetAssembly(string pluginId);

    /// <summary>
    /// 获取全部已激活插件的清单
    /// </summary>
    /// <remarks>
    /// 只含插件标识、版本与程序集简名，不交出程序集句柄。
    /// 需要程序集时用 <see cref="GetAssembly"/> 取。
    /// </remarks>
    /// <returns>已激活插件快照清单</returns>
    IReadOnlyList<FurionActivePluginSnapshot> GetAssemblies();

    /// <summary>
    /// 获取插件入口实例
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <returns>插件实例，未激活或无入口类型时为空</returns>
    object? GetPlugin(string pluginId);

    /// <summary>
    /// 判断插件是否被激活期看门狗隔离
    /// </summary>
    /// <remarks>
    /// 被隔离的插件装载上下文保留到宿主重启。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>被隔离返回真</returns>
    bool IsQuarantined(string pluginId);

    /// <summary>
    /// 取走最近一次激活失败的装载上下文信息
    /// </summary>
    /// <remarks>
    /// 取走后清除，无失败记录时返回空。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <returns>失败的装载上下文信息，无记录时为空</returns>
    FurionPluginActivationFailure? ConsumeActivationAttempt(string pluginId);
}
