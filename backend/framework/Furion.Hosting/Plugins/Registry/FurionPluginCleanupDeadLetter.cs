// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件残留清理放弃条目
/// </summary>
/// <remarks>
/// 残留指卸载后没有删干净的插件目录或文件。
/// 连续删除失败达到配置上限后不再重试，需要人工处理。
/// 同名插件重新安装或残留删除成功后本条记录撤销。
/// </remarks>
/// <param name="PluginId">插件标识</param>
/// <param name="Attempts">累计尝试次数</param>
public sealed record FurionPluginCleanupDeadLetter(string PluginId, int Attempts);
