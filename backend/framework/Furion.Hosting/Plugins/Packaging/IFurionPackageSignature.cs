// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Packaging;

/// <summary>
/// 插件包作者签名协议
/// </summary>
/// <remarks>
/// 签名载荷由规范化清单 JSON 与入口程序集 SHA-256 摘要用换行拼接。
/// 清单必须包含包内容摘要 <c>packageSha256</c>，由安装期重算比对。
/// 宿主可在 <c>AddFurion</c> 前注册自己的实现替换默认验签。
/// </remarks>
public interface IFurionPackageSignature
{
    /// <summary>
    /// 支持的唯一算法名
    /// </summary>
    const string AlgorithmName = "RSA-SHA256";

    /// <summary>
    /// 当前签名方案版本
    /// </summary>
    /// <remarks>
    /// 作者声明字段、打包推导的宿主消费字段与包内容摘要都纳入签名。
    /// 未知字段会被剔除。
    /// 旧版本签名的包不再接受，须用当前版本重新签名。
    /// </remarks>
    static int CurrentVersion => FurionPluginSignature.CurrentVersion;

    /// <summary>
    /// 生成当前版本的规范化清单 JSON
    /// </summary>
    /// <remarks>
    /// 根对象只保留纳入签名的字段，剔除签名属性，属性按名排序。
    /// 输出无空白的紧凑 JSON。
    /// </remarks>
    /// <param name="manifestJson">清单 JSON 文本</param>
    /// <param name="signatureVersion">签名方案版本，必须等于 <see cref="CurrentVersion"/></param>
    /// <returns>规范化后的 JSON 文本</returns>
    /// <exception cref="System.ArgumentNullException">清单 JSON 为空时抛出</exception>
    /// <exception cref="System.ArgumentOutOfRangeException">签名方案版本不是当前版本时抛出</exception>
    /// <exception cref="System.Text.Json.JsonException">清单 JSON 非法时抛出</exception>
    string CreateCanonicalManifestJson(string manifestJson, int signatureVersion);

    /// <summary>
    /// 生成规范化清单的 UTF-8 字节
    /// </summary>
    /// <param name="manifestJson">清单 JSON 文本</param>
    /// <param name="signatureVersion">签名方案版本，必须等于 <see cref="CurrentVersion"/></param>
    /// <returns>不带字节顺序标记的 UTF-8 字节</returns>
    /// <exception cref="System.ArgumentNullException">清单 JSON 为空时抛出</exception>
    /// <exception cref="System.ArgumentOutOfRangeException">签名方案版本不是当前版本时抛出</exception>
    /// <exception cref="System.Text.Json.JsonException">清单 JSON 非法时抛出</exception>
    byte[] CreateCanonicalManifestJsonBytes(string manifestJson, int signatureVersion);

    /// <summary>
    /// 生成签名载荷
    /// </summary>
    /// <param name="canonicalManifestJson">规范化清单 JSON</param>
    /// <param name="entrySha256Hex">入口程序集 SHA-256 十六进制摘要，可为空，没有入口程序集时只签清单</param>
    /// <returns>签名与验签共用的载荷文本</returns>
    /// <exception cref="System.ArgumentNullException">规范化清单为空时抛出</exception>
    string CreateSignaturePayload(string canonicalManifestJson, string? entrySha256Hex);

    /// <summary>
    /// 计算入口程序集 SHA-256 摘要
    /// </summary>
    /// <param name="entryStream">入口程序集流</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>大写十六进制摘要</returns>
    /// <exception cref="System.ArgumentNullException">流为空时抛出</exception>
    Task<string> ComputeEntrySha256HexAsync(Stream entryStream, CancellationToken cancellationToken = default);

    /// <summary>
    /// 验证作者签名
    /// </summary>
    /// <remarks>
    /// 版本不合法、算法不符、指纹不匹配、载荷不符都返回假。
    /// 密码学异常不会抛给调用方。
    /// </remarks>
    /// <param name="signature">作者签名</param>
    /// <param name="canonicalManifestJson">规范化清单 JSON</param>
    /// <param name="entrySha256Hex">入口程序集 SHA-256 十六进制摘要，可为空</param>
    /// <returns>验证通过返回真，否则返回假</returns>
    /// <exception cref="System.ArgumentNullException">签名或规范化清单为空时抛出</exception>
    bool Verify(FurionPluginSignature signature, string canonicalManifestJson, string? entrySha256Hex);
}
