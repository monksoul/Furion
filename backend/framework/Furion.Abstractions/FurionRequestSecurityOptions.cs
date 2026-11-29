// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.HttpOverrides;

namespace Furion;

/// <summary>
/// 请求安全分组选项
/// </summary>
/// <remarks>
/// 含请求签名与限流。
/// 配置节 Furion:RequestSecurity。
/// </remarks>
public sealed class FurionRequestSecurityOptions
{
    /// <summary>
    /// 外部登录回调地址的公共基地址，默认空
    /// </summary>
    /// <remarks>
    /// 形如 https://app.example.com，不含路径、查询串与片段。
    /// 配置后外部登录回调地址固定用它拼接，不再读取请求 Host 头。
    /// 未配置时只接受本机回环请求推导回调地址，生产部署必须显式配置。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public string? AuthenticationCallbackBaseUrl
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    }

    /// <summary>
    /// 是否按转发头还原客户端地址与协议
    /// </summary>
    /// <remarks>
    /// 默认真，采信来源取原生转发头选项的已知代理与已知网络。
    /// 默认只信本机回环，反向代理在其他机器上时经原生选项追加可信代理与网段。
    /// 关闭后只认直连地址，反向代理下按 IP 限流退化为全站共享额度，<c>Secure</c> Cookie 判定失真。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public bool HonorForwardedHeaders
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = true;

    /// <summary>
    /// 采信的转发头
    /// </summary>
    /// <remarks>
    /// 默认采信 X-Forwarded-For 与 X-Forwarded-Proto，即客户端地址与协议两项。
    /// 只在按转发头还原开启时生效。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public ForwardedHeaders ForwardedHeaders
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;

    /// <summary>
    /// 是否启用请求完整性签名校验
    /// </summary>
    /// <remarks>
    /// 默认真，清单里声明 <c>integrity</c> 的端点按 HMAC-SHA256 验签。
    /// 置假时宿主启动直接失败。
    /// 关闭某端点验签就移除该端点的 <c>integrity</c> 声明。
    /// </remarks>
    public bool RequireSignature
    {
        get;
        init;
    } = true;

    /// <summary>
    /// 请求签名防重放窗口，默认 5 分钟
    /// </summary>
    /// <remarks>
    /// 时间戳与随机串超出当前时刻前后这个时间跨度就按重放拒绝。
    /// 窗口至少 1 秒且必须为整秒。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public TimeSpan SignatureReplayWindow
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = TimeSpan.FromMinutes(5);

    /// <summary>
    /// 请求签名随机串清扫间隔，默认 256
    /// </summary>
    /// <remarks>
    /// 按登记次数计，每满这个次数清扫一次过期记录。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public int SignatureNonceCleanupInterval
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = 256;

    /// <summary>
    /// 签名随机串记录总容量，默认 200000
    /// </summary>
    /// <remarks>
    /// 记录只存在进程内，写满后新请求一律按重放拒绝。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public int SignatureNonceCapacity
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = 200_000;

    /// <summary>
    /// 单个分区的随机串记录容量，默认 0
    /// </summary>
    /// <remarks>
    /// 为 0 时按总容量四分之一推导。
    /// 分区写满只拒绝该分区的新请求，其他分区照常通过。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public int SignatureNoncePartitionCapacity
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    }

    /// <summary>
    /// 是否启用按客户端 IP 限流
    /// </summary>
    /// <remarks>
    /// 默认真。
    /// 关闭后端点上的限流声明失效。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public bool IpRateLimitEnabled
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = true;

    /// <summary>
    /// IP 固定窗口放行上限，默认 10 次
    /// </summary>
    /// <remarks>
    /// 只在按客户端 IP 限流开启时生效。
    /// 只对登录、挑战与回调端点生效，刷新令牌端点不占用这个额度。
    /// 配置键 Furion:RequestSecurity:IpRateLimitPermitLimit。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public int IpRateLimitPermitLimit
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = 10;

    /// <summary>
    /// IP 限流窗口长度，默认 1 分钟
    /// </summary>
    /// <remarks>
    /// 只在按客户端 IP 限流开启时生效。
    /// 配置键 Furion:RequestSecurity:IpRateLimitWindow。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public TimeSpan IpRateLimitWindow
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// 跟踪的客户端数量上界，默认 100000
    /// </summary>
    /// <remarks>
    /// 只在按客户端 IP 限流开启时生效，登录与续期限流器各自独立计数。
    /// 达上界后新客户端共用一个溢出额度桶，不淘汰仍在窗口内的客户端。
    /// 配置键 Furion:RequestSecurity:IpRateLimitMaxTrackedClients。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public int IpRateLimitMaxTrackedClients
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = 100_000;

    /// <summary>
    /// 单次清理淘汰客户端上限，默认 1024
    /// </summary>
    /// <remarks>
    /// 只在按客户端 IP 限流开启时生效。
    /// 过期条目不受该预算限制。
    /// 配置键 Furion:RequestSecurity:IpRateLimitSweepBudget。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public int IpRateLimitSweepBudget
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = 1024;

    /// <summary>
    /// 刷新令牌端点限流放行上限，默认 60 次
    /// </summary>
    /// <remarks>
    /// 只在按客户端 IP 限流开启时生效。
    /// 只对刷新令牌端点生效，超限返回 429。
    /// 配置键 Furion:RequestSecurity:RefreshRateLimitPermitLimit。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public int RefreshRateLimitPermitLimit
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = 60;

    /// <summary>
    /// 刷新令牌端点限流窗口长度，默认 1 分钟
    /// </summary>
    /// <remarks>
    /// 只在按客户端 IP 限流开启时生效。
    /// 配置键 Furion:RequestSecurity:RefreshRateLimitWindow。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public TimeSpan RefreshRateLimitWindow
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = TimeSpan.FromMinutes(1);

    /// <summary>
    /// 是否已冻结
    /// </summary>
    private bool _frozen;

    /// <summary>
    /// 已冻结时拒绝修改
    /// </summary>
    /// <exception cref="NotSupportedException">校验后再次修改时抛出</exception>
    private void ThrowIfFrozen()
    {
        if (_frozen)
        {
            throw new NotSupportedException("Request security options are frozen after validation; change them only during host configuration.");
        }
    }

    /// <summary>
    /// 校验分组配置
    /// </summary>
    /// <exception cref="ArgumentException">回调基地址不是绝对 HTTP 或 HTTPS 地址或带路径、查询串、片段时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">重放窗口不足 1 秒或不是整秒，随机串与限流参数非法时抛出</exception>
    internal void Validate()
    {
        if (!string.IsNullOrWhiteSpace(AuthenticationCallbackBaseUrl))
        {
            if (!Uri.TryCreate(AuthenticationCallbackBaseUrl, UriKind.Absolute, out var callbackBase)
                || (callbackBase.Scheme != Uri.UriSchemeHttp && callbackBase.Scheme != Uri.UriSchemeHttps)
                || callbackBase.AbsolutePath != "/"
                || !string.IsNullOrEmpty(callbackBase.Query)
                || !string.IsNullOrEmpty(callbackBase.Fragment))
            {
                throw new ArgumentException("AuthenticationCallbackBaseUrl must be an absolute HTTP or HTTPS URI without a path, query or fragment.", nameof(AuthenticationCallbackBaseUrl));
            }
        }

        if (SignatureReplayWindow < TimeSpan.FromSeconds(1) || SignatureReplayWindow.Ticks % TimeSpan.TicksPerSecond != 0)
        {
            throw new ArgumentOutOfRangeException(nameof(SignatureReplayWindow), "SignatureReplayWindow must be at least 1 second and a whole number of seconds.");
        }

        if (SignatureNonceCleanupInterval <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(SignatureNonceCleanupInterval), "SignatureNonceCleanupInterval must be positive.");
        }

        if (SignatureNonceCapacity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(SignatureNonceCapacity), "SignatureNonceCapacity must be positive.");
        }

        if (SignatureNoncePartitionCapacity < 0 || SignatureNoncePartitionCapacity > SignatureNonceCapacity)
        {
            throw new ArgumentOutOfRangeException(nameof(SignatureNoncePartitionCapacity), "SignatureNoncePartitionCapacity must be zero or positive and not greater than SignatureNonceCapacity.");
        }

        if (IpRateLimitPermitLimit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(IpRateLimitPermitLimit), "IpRateLimitPermitLimit must be positive.");
        }

        if (IpRateLimitWindow <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(IpRateLimitWindow), "IpRateLimitWindow must be positive.");
        }

        if (IpRateLimitMaxTrackedClients <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(IpRateLimitMaxTrackedClients), "IpRateLimitMaxTrackedClients must be positive.");
        }

        if (IpRateLimitSweepBudget <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(IpRateLimitSweepBudget), "IpRateLimitSweepBudget must be positive.");
        }

        if (RefreshRateLimitPermitLimit <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(RefreshRateLimitPermitLimit), "RefreshRateLimitPermitLimit must be positive.");
        }

        if (RefreshRateLimitWindow <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(RefreshRateLimitWindow), "RefreshRateLimitWindow must be positive.");
        }

        _frozen = true;
    }

    /// <summary>
    /// 创建独立快照
    /// </summary>
    /// <returns>分组配置的副本</returns>
    internal FurionRequestSecurityOptions Snapshot() => (FurionRequestSecurityOptions)MemberwiseClone();
}
