// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Events;

/// <summary>
/// 可观测事件标记
/// </summary>
/// <remarks>
/// 实现本接口的事件即使没有订阅者，也写入事件观测缓冲。
/// </remarks>
public interface IFurionObservableEvent;
