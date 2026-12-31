// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Feeds;

/// <summary>
/// 源里的插件图标
/// </summary>
/// <param name="Content">图标文件字节</param>
/// <param name="ContentType">图标 MIME 类型</param>
public sealed record FurionPluginFeedIcon(byte[] Content, string ContentType);
