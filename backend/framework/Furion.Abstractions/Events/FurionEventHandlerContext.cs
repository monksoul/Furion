// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Events;

/// <summary>
/// 事件处理器拿到的上下文
/// </summary>
/// <remarks>
/// 处理期间只读，不要改动负载里的对象。
/// </remarks>
/// <typeparam name="TEvent">事件类型</typeparam>
/// <param name="Payload">事件负载，即这次要处理的数据</param>
public sealed record FurionEventHandlerContext<TEvent>(TEvent Payload);
