// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Packaging;

/// <summary>
/// 插件包作者信任策略
/// </summary>
/// <remarks>
/// 决定未签名或不受信作者的包能否安装，宿主默认取 <c>Strict</c>。
/// <c>Strict</c> 与 <c>Warn</c> 以外的取值会被拒绝。
/// <c>Unknown</c> 表示未设置，校验阶段拒绝。
/// </remarks>
public enum FurionPackageTrustPolicy
{
    /// <summary>
    /// 未设置，校验拒绝
    /// </summary>
    Unknown = 0,

    /// <summary>
    /// 拒绝未签名或不受信作者的包
    /// </summary>
    Strict = 1,

    /// <summary>
    /// 记录警告后放行，只适合开发与内网联调
    /// </summary>
    Warn = 2
}
