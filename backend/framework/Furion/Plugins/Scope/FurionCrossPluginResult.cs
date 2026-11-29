// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Scope;

/// <summary>
/// 跨插件解析结果
/// </summary>
/// <remarks>
/// 返回本对象表示类型是插件契约。
/// 实例为空表示契约暂无提供方，不回退宿主。
/// </remarks>
/// <param name="Instance">解析到的实例，没有提供方时为空</param>
internal sealed record FurionCrossPluginResult(object? Instance);
