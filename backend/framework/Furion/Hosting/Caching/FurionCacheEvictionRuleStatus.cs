// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting.Caching;

/// <summary>
/// 一条缓存驱逐规则的判定结果
/// </summary>
/// <remarks>
/// 原因取值见 <see cref="FurionCacheEvictionRules" /> 的原因常量。
/// </remarks>
/// <param name="Name">规则名</param>
/// <param name="AnchorType">规则对应的锚点实现类型</param>
/// <param name="Enabled">本次是否执行</param>
/// <param name="Reason">判定原因</param>
internal sealed record FurionCacheEvictionRuleStatus(string Name, Type AnchorType, bool Enabled, string Reason);
