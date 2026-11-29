// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events;
using Furion.Mvc;
using Furion.Plugins.Scope;
using Microsoft.AspNetCore.Mvc;

namespace Furion.Samples.PluginDemo.Controllers;

/// <summary>
/// 样板控制器
/// </summary>
[FurionController]
public sealed class DemoController
{
    /// <summary>
    /// 当前插件身份
    /// </summary>
    private readonly IFurionPluginIdentity _identity;

    /// <summary>
    /// 进程内事件总线
    /// </summary>
    private readonly IFurionEventBus _eventBus;

    /// <summary>
    /// 初始化样板控制器
    /// </summary>
    /// <param name="identity">当前插件身份</param>
    /// <param name="eventBus">进程内事件总线</param>
    public DemoController(IFurionPluginIdentity identity, IFurionEventBus eventBus)
    {
        _identity = identity;
        _eventBus = eventBus;
    }

    /// <summary>
    /// 问候端点
    /// </summary>
    /// <returns>问候文本</returns>
    [HttpGet("hello")]
    public string Hello() => $"hello from {_identity.PluginId}";

    /// <summary>
    /// 读取计数
    /// </summary>
    /// <returns>心跳与事件计数</returns>
    [HttpGet("stats")]
    public DemoStats Stats() => new()
    {
        Heartbeats = DemoState.Heartbeats,
        Pings = DemoState.Pings
    };

    /// <summary>
    /// 发布问候事件
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>当前事件计数</returns>
    [HttpPost("ping")]
    public async Task<long> PingAsync(CancellationToken cancellationToken)
    {
        await _eventBus.PublishAsync(new DemoPingEvent("ping", DateTimeOffset.UtcNow), cancellationToken).ConfigureAwait(false);
        return DemoState.Pings;
    }
}
