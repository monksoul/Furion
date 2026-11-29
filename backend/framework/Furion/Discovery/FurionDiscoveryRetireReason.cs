// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Discovery;

/// <summary>
/// 发现来源退役的原因
/// </summary>
internal enum FurionDiscoveryRetireReason
{
    /// <summary>
    /// 插件禁用
    /// </summary>
    Disabled = 0,

    /// <summary>
    /// 插件卸载
    /// </summary>
    Uninstalled = 1,

    /// <summary>
    /// 动态产物退役
    /// </summary>
    Retired = 2
}
