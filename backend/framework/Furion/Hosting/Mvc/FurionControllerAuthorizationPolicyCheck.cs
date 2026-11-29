// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting.Mvc;

/// <summary>
/// 一条待校验的插件控制器授权策略引用
/// </summary>
/// <param name="PluginId">归属插件标识</param>
/// <param name="ControllerName">控制器名</param>
/// <param name="ActionName">动作名</param>
/// <param name="Policy">动作引用的授权策略名</param>
internal readonly record struct FurionControllerAuthorizationPolicyCheck(string PluginId, string ControllerName, string ActionName, string Policy);
