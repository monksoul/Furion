// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Configuration;

/// <summary>
/// 运行时配置的保存方式
/// </summary>
/// <remarks>
/// 不指定时保存到文件。
/// </remarks>
public enum FurionConfigurationPersistence
{
    /// <summary>
    /// 未设置或旧数据无法识别
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// 保存到文件
    /// </summary>
    /// <remarks>
    /// 默认取值，写入落到大脑的数据目录，重启后自动恢复。
    /// </remarks>
    File = 1,

    /// <summary>
    /// 只留在内存
    /// </summary>
    /// <remarks>
    /// 写入只放在进程内存里，进程退出就没了。
    /// 适合配置以外部来源为准、重启后不必保留写入的部署和一次性环境。
    /// </remarks>
    Memory = 2,
}
