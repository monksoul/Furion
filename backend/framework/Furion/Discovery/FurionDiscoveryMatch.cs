// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Discovery;

/// <summary>
/// 一次发现命中的结果
/// </summary>
/// <remarks>
/// 记录某个类型被哪条声明以哪种方式匹配到。
/// 只在装载回调期间有效，长期保存会阻止插件程序集回收。
/// 匹配时不实例化特性。
/// </remarks>
/// <param name="Source">命中来源</param>
/// <param name="Type">命中类型</param>
/// <param name="Signal">胜出信号</param>
/// <param name="Evidence">胜出证据，具体命中的契约、特性或清单类型全名</param>
internal sealed record FurionDiscoveryMatch(FurionDiscoverySource Source, Type Type, FurionDiscoveryDeclarationKind Signal, string? Evidence);
