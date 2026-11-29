// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Events;

/// <summary>
/// 只允许大脑发布的系统事件
/// </summary>
/// <remarks>
/// 这类事件描述宿主自身的状态变更，只有大脑能发布。
/// 插件发布会被拒绝，订阅方按事件里的标识做清理。
/// </remarks>
public interface IFurionHostOnlyEvent;
