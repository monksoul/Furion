// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 生产安全门选项
/// </summary>
/// <remarks>
/// 绑定配置节 Furion:Security。
/// </remarks>
internal sealed class FurionProductionSafetyOptions
{
    /// <summary>
    /// 配置节名
    /// </summary>
    public const string ConfigurationSectionName = "Furion:Security";

    /// <summary>
    /// 是否允许密钥环不可写时继续启动，默认假
    /// </summary>
    /// <remarks>
    /// 密钥环不可写时配置机密值与外部登录状态退化为进程内密钥，重启与其他实例都解不开。
    /// 非开发环境默认拒绝启动，只在单实例且无持久机密的部署里设为真。
    /// </remarks>
    public bool AllowEphemeralKeys { get; set; }
}
