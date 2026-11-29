// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;

namespace Furion.Sandbox.Models;

/// <summary>
/// 管理控制台引导载荷
/// </summary>
/// <remarks>
/// 字段名和形状必须与前端壳一致，否则前端读不到。
/// </remarks>
/// <param name="ApiPrefix">平台 API 前缀</param>
/// <param name="BrainVersion">大脑版本号</param>
/// <param name="Plugins">带前端的普通插件清单</param>
public sealed record FurionSandboxFrontendBootstrap(
    string ApiPrefix,
    string BrainVersion,
    IReadOnlyList<FurionSandboxFrontendPlugin> Plugins);

/// <summary>
/// 引导载荷里的单个插件前端注册
/// </summary>
/// <remarks>
/// 载荷不含插件端点清单。
/// </remarks>
/// <param name="PluginId">插件标识</param>
/// <param name="Version">插件版本</param>
/// <param name="Name">展示名称</param>
/// <param name="Description">功能描述，可为空</param>
/// <param name="AssetsBase">插件静态资源基地址</param>
/// <param name="Frontend">清单前端声明</param>
public sealed record FurionSandboxFrontendPlugin(
    string PluginId,
    string Version,
    string Name,
    string? Description,
    string AssetsBase,
    FurionPluginFrontend Frontend);
