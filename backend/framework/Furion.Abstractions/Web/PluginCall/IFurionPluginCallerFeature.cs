// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.PluginCall;

/// <summary>
/// 插件调用方身份
/// </summary>
/// <remarks>
/// 只有验签通过的请求才带本特性。
/// </remarks>
public interface IFurionPluginCallerFeature
{
    /// <summary>
    /// 调用方插件标识
    /// </summary>
    string CallerPluginId { get; }

    /// <summary>
    /// 调用方租户标识
    /// </summary>
    /// <remarks>
    /// 没有租户时为空。
    /// </remarks>
    string? TenantId { get; }
}
