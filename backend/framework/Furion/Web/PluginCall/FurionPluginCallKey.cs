// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Security.Cryptography;

namespace Furion.Web.PluginCall;

/// <summary>
/// 插件调用密钥
/// </summary>
/// <remarks>
/// 每个进程一份，启动时随机生成，进程重启即换新密钥。
/// 只放在进程内单例里，不写配置、不进日志、不给插件。
/// 签名只对声明的调用方有效，旧密钥签出的请求全部失效。
/// </remarks>
internal sealed class FurionPluginCallKey
{
    /// <summary>
    /// 调用方密钥派生标签
    /// </summary>
    private const string CallerKeyLabel = "furion-plugin-call:";

    /// <summary>
    /// 派生密钥缓存上限
    /// </summary>
    private const int MaxCachedCallerKeys = 1024;

    /// <summary>
    /// 进程主密钥
    /// </summary>
    private readonly byte[] _masterKey;

    /// <summary>
    /// 按调用方缓存的派生密钥
    /// </summary>
    private readonly ConcurrentDictionary<string, byte[]> _callerKeys = new(StringComparer.Ordinal);

    /// <summary>
    /// 初始化插件调用密钥
    /// </summary>
    public FurionPluginCallKey()
    {
        var bytes = new byte[FurionDefaults.PluginCallKeyBytes];
        RandomNumberGenerator.Fill(bytes);
        _masterKey = bytes;
    }

    /// <summary>
    /// 按调用方计算签名
    /// </summary>
    /// <param name="callerPluginId">调用方插件标识</param>
    /// <param name="payload">规范化载荷</param>
    /// <returns>签名头取值</returns>
    /// <exception cref="ArgumentNullException">调用方标识或载荷为空时抛出</exception>
    /// <exception cref="ArgumentException">调用方插件标识为空或只含空白时抛出</exception>
    public string Sign(string callerPluginId, string payload)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(callerPluginId);
        ArgumentNullException.ThrowIfNull(payload);
        return FurionPluginCallProtocol.Sign(DeriveCallerKey(callerPluginId), payload);
    }

    /// <summary>
    /// 按调用方校验签名
    /// </summary>
    /// <param name="callerPluginId">调用方插件标识</param>
    /// <param name="payload">规范化载荷</param>
    /// <param name="signature">请求头里的签名取值</param>
    /// <returns>签名匹配时返回真</returns>
    /// <exception cref="ArgumentNullException">调用方标识、载荷或签名为空时抛出</exception>
    /// <exception cref="ArgumentException">调用方插件标识为空或只含空白时抛出</exception>
    public bool Verify(string callerPluginId, string payload, string signature)
    {
        ArgumentNullException.ThrowIfNull(signature);
        var expected = Sign(callerPluginId, payload);
        return CryptographicOperations.FixedTimeEquals(
            MemoryMarshal.AsBytes(expected.AsSpan()),
            MemoryMarshal.AsBytes(signature.AsSpan()));
    }

    /// <summary>
    /// 派生指定调用方的签名密钥
    /// </summary>
    /// <remarks>
    /// 缓存达到上限后不再写入，缓存外的调用方每次重新派生。
    /// </remarks>
    /// <param name="callerPluginId">调用方插件标识</param>
    /// <returns>32 字节签名密钥</returns>
    private byte[] DeriveCallerKey(string callerPluginId)
    {
        if (_callerKeys.TryGetValue(callerPluginId, out var cached))
        {
            return cached;
        }

        var derived = HMACSHA256.HashData(_masterKey, Encoding.UTF8.GetBytes(CallerKeyLabel + callerPluginId));
        return _callerKeys.Count < MaxCachedCallerKeys
            ? _callerKeys.GetOrAdd(callerPluginId, derived)
            : derived;
    }
}
