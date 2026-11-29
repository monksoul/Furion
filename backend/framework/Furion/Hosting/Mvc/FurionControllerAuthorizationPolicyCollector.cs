// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting.Mvc;

/// <summary>
/// 收集插件控制器授权策略引用
/// </summary>
/// <remarks>
/// 模型构建期只登记，不访问策略提供器。
/// </remarks>
internal sealed class FurionControllerAuthorizationPolicyCollector
{
    /// <summary>
    /// 待校验项集合
    /// </summary>
    private readonly ConcurrentDictionary<FurionControllerAuthorizationPolicyCheck, byte> _checks = new();

    /// <summary>
    /// 登记一条待校验项
    /// </summary>
    /// <param name="pluginId">归属插件标识</param>
    /// <param name="controllerName">控制器名</param>
    /// <param name="actionName">动作名</param>
    /// <param name="policy">动作引用的授权策略名</param>
    internal void Record(string pluginId, string controllerName, string actionName, string policy) =>
        _checks.TryAdd(new FurionControllerAuthorizationPolicyCheck(pluginId, controllerName, actionName, policy), 0);

    /// <summary>
    /// 读取待校验项快照
    /// </summary>
    /// <returns>待校验项清单</returns>
    internal IReadOnlyList<FurionControllerAuthorizationPolicyCheck> Snapshot() => [.. _checks.Keys];
}
