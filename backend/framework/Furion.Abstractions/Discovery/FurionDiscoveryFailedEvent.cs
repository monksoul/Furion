// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Discovery;

/// <summary>
/// 一个类型在发现阶段装配失败时发布的事件
/// </summary>
/// <remarks>
/// 每有一个类型装配失败就发布一次。
/// 失败冻结码是发布后不再更改的错误编号。
/// </remarks>
/// <param name="PluginId">插件标识，表示失败的声明属于哪个插件</param>
/// <param name="Kind">声明方式</param>
/// <param name="TypeName">声明类型全名，含命名空间</param>
/// <param name="FailureCode">失败冻结码</param>
public sealed record FurionDiscoveryFailedEvent(string PluginId, FurionDiscoveryDeclarationKind Kind, string TypeName, string FailureCode) : IFurionHostOnlyEvent;
