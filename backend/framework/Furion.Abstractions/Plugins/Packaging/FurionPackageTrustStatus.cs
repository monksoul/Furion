// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Packaging;

/// <summary>
/// 插件包作者信任状态
/// </summary>
/// <remarks>
/// 签名校验通过才进入信任判定。
/// 签名无效的包直接拒绝，枚举里没有对应取值。
/// </remarks>
public enum FurionPackageTrustStatus
{
    /// <summary>
    /// 未设置或旧数据无法识别
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// 清单无作者签名
    /// </summary>
    Unsigned = 1,

    /// <summary>
    /// 签名有效且公钥指纹在受信库
    /// </summary>
    Trusted = 2,

    /// <summary>
    /// 签名有效但公钥指纹不在受信库
    /// </summary>
    Untrusted = 3
}
