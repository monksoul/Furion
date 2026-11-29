// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Discovery;

/// <summary>
/// 自动发现留下的一条结果记录
/// </summary>
/// <remarks>
/// 记录说明在哪个插件里找到了什么类型。
/// 只存类型名与程序集名，不持有类型或程序集实例。
/// 读取记录不会加载程序集，也不会挡住插件卸载。
/// </remarks>
/// <param name="PluginId">插件标识，表示这条记录属于哪个插件</param>
/// <param name="Family">发现族名，记录按族分组，同一族作用相同</param>
/// <param name="ContractTypeName">契约类型全名</param>
/// <param name="ImplementationTypeName">实现类型全名，真正干活的类型</param>
/// <param name="SourceAssembly">来源程序集简单名</param>
/// <param name="DeclarationKind">声明方式</param>
/// <param name="Status">登记状态</param>
/// <param name="FailureCode">失败冻结码，装配失败时的错误编号</param>
/// <param name="TimestampUtc">记录时间戳，UTC 时间</param>
public sealed record FurionDiscoveryRecord(
    string PluginId,
    string Family,
    string? ContractTypeName,
    string ImplementationTypeName,
    string SourceAssembly,
    FurionDiscoveryDeclarationKind DeclarationKind,
    FurionDiscoveryStatus Status,
    string? FailureCode,
    DateTimeOffset TimestampUtc)
{
    /// <summary>
    /// 胜出证据，说明哪条声明让这个类型被选中
    /// </summary>
    /// <remarks>
    /// 值为让这个类型胜出的来源类型全名。
    /// </remarks>
    public string? Evidence { get; init; }
}
