// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Hosting.PlatformModules;

/// <summary>
/// 启动期已观测到的安全事实
/// </summary>
/// <remarks>
/// 标记只会置真，不能撤回。
/// </remarks>
internal sealed class FurionProductionSafetyFacts
{
    /// <summary>
    /// 配置保护密钥是否为进程内临时密钥
    /// </summary>
    public bool ConfigurationKeysEphemeral { get; private set; }

    /// <summary>
    /// 外部登录状态保护密钥是否为进程内临时密钥
    /// </summary>
    public bool ExternalLoginKeysEphemeral { get; private set; }

    /// <summary>
    /// 标记配置保护密钥退化为临时密钥
    /// </summary>
    public void MarkConfigurationKeysEphemeral() => ConfigurationKeysEphemeral = true;

    /// <summary>
    /// 标记外部登录状态保护密钥退化为临时密钥
    /// </summary>
    public void MarkExternalLoginKeysEphemeral() => ExternalLoginKeysEphemeral = true;
}
