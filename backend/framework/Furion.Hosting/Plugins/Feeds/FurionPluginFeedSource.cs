// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Feeds;

/// <summary>
/// 插件包源
/// </summary>
/// <remarks>
/// 源类型只有 <c>http</c> 与 <c>local</c> 两种。
/// <c>http</c> 源指向协议索引地址。
/// <c>local</c> 源指向存放 <c>.fpkg</c> 文件的本地目录。
/// </remarks>
/// <param name="Id">源标识</param>
/// <param name="Name">显示名称</param>
/// <param name="Kind">源类型，取值 http 或 local</param>
/// <param name="Location">索引地址或本地目录</param>
/// <param name="Enabled">是否参与搜索</param>
public sealed record FurionPluginFeedSource(string Id, string Name, string Kind, string Location, bool Enabled);
