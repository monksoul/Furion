// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Plugins.Packaging;

/// <summary>
/// 不受信作者拒绝安装的结构化细节
/// </summary>
/// <remarks>
/// 随 <see cref="FurionPluginOperationException" /> 的结构化细节一起返回。
/// 管理端凭指纹批准作者后重试安装。
/// 属性只读，with 表达式不能改出空标识、空指纹或空署名。
/// </remarks>
public sealed record FurionPackageTrustDenial
{
    /// <summary>
    /// 初始化不受信作者拒绝安装的结构化细节
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="fingerprint">不受信作者公钥指纹</param>
    /// <param name="signer">作者署名</param>
    /// <exception cref="ArgumentException">插件标识、指纹或署名为空或只含空白时抛出</exception>
    public FurionPackageTrustDenial(string pluginId, string fingerprint, string signer)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentException.ThrowIfNullOrWhiteSpace(fingerprint);
        ArgumentException.ThrowIfNullOrWhiteSpace(signer);
        PluginId = pluginId;
        Fingerprint = fingerprint;
        Signer = signer;
    }

    /// <summary>
    /// 插件标识
    /// </summary>
    public string PluginId { get; }

    /// <summary>
    /// 不受信作者公钥指纹
    /// </summary>
    public string Fingerprint { get; }

    /// <summary>
    /// 作者署名
    /// </summary>
    public string Signer { get; }
}
