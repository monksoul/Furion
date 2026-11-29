// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 保留身份拒绝安装的结构化细节
/// </summary>
/// <remarks>
/// 随 <see cref="FurionPluginOperationException" /> 的结构化细节一起返回。
/// 原因取 <see cref="ReservedPrefix" /> 或 <see cref="ReservedMountSlot" />。
/// </remarks>
public sealed record FurionReservedIdentityDenial
{
    /// <summary>
    /// 初始化保留身份拒绝安装的结构化细节
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="reason">保留身份原因</param>
    /// <exception cref="ArgumentException">插件标识或原因标识为空或只含空白时抛出</exception>
    public FurionReservedIdentityDenial(string pluginId, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        PluginId = pluginId;
        Reason = reason;
    }

    /// <summary>
    /// 保留前缀原因标识
    /// </summary>
    public const string ReservedPrefix = "reservedPrefix";

    /// <summary>
    /// 保留特权挂载槽原因标识
    /// </summary>
    public const string ReservedMountSlot = "reservedMountSlot";

    /// <summary>
    /// 插件标识
    /// </summary>
    public string PluginId { get; init; }

    /// <summary>
    /// 保留身份原因
    /// </summary>
    public string Reason { get; init; }
}
