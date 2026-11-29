// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Discovery;

/// <summary>
/// 发现记录的内置族名
/// </summary>
/// <remarks>
/// 族名是发现记录的分组标识，同族记录作用相同。
/// </remarks>
internal static class FurionDiscoveryFamilyNames
{
    /// <summary>
    /// 事件处理器族名
    /// </summary>
    public const string EventHandler = "events.handler";

    /// <summary>
    /// MVC 应用部件族名
    /// </summary>
    public const string ApplicationPart = "mvc.application-part";

    /// <summary>
    /// 清单 HTTP 端点族名
    /// </summary>
    public const string Endpoint = "http.endpoint";

    /// <summary>
    /// 发现来源级观测族名
    /// </summary>
    public const string Source = "discovery.source";
}
