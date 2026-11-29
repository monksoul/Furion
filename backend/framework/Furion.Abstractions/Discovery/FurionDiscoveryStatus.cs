// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Discovery;

/// <summary>
/// 发现记录的登记状态
/// </summary>
/// <remarks>
/// 被覆盖表示同一个契约上已经有更新的记录。
/// </remarks>
public enum FurionDiscoveryStatus
{
    /// <summary>
    /// 未设置或旧数据无法识别
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// 记录已生效
    /// </summary>
    Active = 1,

    /// <summary>
    /// 记录已被覆盖，不再生效
    /// </summary>
    Superseded = 2,

    /// <summary>
    /// 装配失败，对应功能不可用
    /// </summary>
    Failed = 3
}
