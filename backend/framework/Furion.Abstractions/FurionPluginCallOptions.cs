// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion;

/// <summary>
/// 插件互调分组选项
/// </summary>
/// <remarks>
/// 对应配置节 Furion:PluginCall。
/// </remarks>
public sealed class FurionPluginCallOptions
{
    /// <summary>
    /// 插件 HTTP 调用基地址，默认 <see cref="FurionDefaults.DefaultEndpointClientBaseUrl"/>
    /// </summary>
    /// <remarks>
    /// 大脑优先从宿主真实监听地址自动解析，只有反向代理等特殊场景才需要显式配置。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public string EndpointClientBaseUrl
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = FurionDefaults.DefaultEndpointClientBaseUrl;

    /// <summary>
    /// 插件 HTTP 调用超时，默认 30 秒
    /// </summary>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public TimeSpan EndpointClientTimeout
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 插件调用请求体上限，默认 1 MB
    /// </summary>
    /// <remarks>
    /// 序列化后的请求体超过上限就拒绝。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public long EndpointClientMaxBodyBytes
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = 1024 * 1024;

    /// <summary>
    /// 插件调用响应体上限，默认 1 MB
    /// </summary>
    /// <remarks>
    /// 响应体超过上限就放弃读取。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public long EndpointClientMaxResponseBytes
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = 1024 * 1024;

    /// <summary>
    /// 插件调用重试次数，默认 0 表示不重试
    /// </summary>
    /// <remarks>
    /// 只对幂等方法 GET、PUT、DELETE、QUERY 生效。
    /// 只重试 408、429、500、502、503、504 与网络异常。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public int EndpointClientRetryCount
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = 0;

    /// <summary>
    /// 插件调用重试间隔，默认 200 毫秒
    /// </summary>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public TimeSpan EndpointClientRetryDelay
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// 插件互调最大嵌套层数，默认 8
    /// </summary>
    /// <remarks>
    /// 超过上限就拒绝这次调用。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public int MaxDepth
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = FurionDefaults.MaxPluginCallDepth;

    /// <summary>
    /// 插件端点调用限时，默认 30 秒
    /// </summary>
    /// <remarks>
    /// 插件处理器超时且未开始响应时回写 504。
    /// 已开始响应时按写出间隔判定，连续无写出才断开。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public TimeSpan InvocationTimeout
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = FurionDefaults.PluginInvocationTimeout;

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
            throw new NotSupportedException("Plugin call options are frozen after validation; change them only during host configuration.");
        }
    }

    /// <summary>
    /// 校验分组配置
    /// </summary>
    /// <exception cref="ArgumentException">调用基地址不是绝对 HTTP 或 HTTPS 地址或带查询串、片段时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">限时、体上限或调用深度非正或超上限，重试参数为负时抛出</exception>
    internal void Validate()
    {
        if (!Uri.TryCreate(EndpointClientBaseUrl, UriKind.Absolute, out var baseUri) || (baseUri.Scheme != Uri.UriSchemeHttp && baseUri.Scheme != Uri.UriSchemeHttps))
        {
            throw new ArgumentException("EndpointClientBaseUrl must be an absolute HTTP or HTTPS URI.", nameof(EndpointClientBaseUrl));
        }

        if (baseUri.Query.Length > 0 || baseUri.Fragment.Length > 0)
        {
            throw new ArgumentException("EndpointClientBaseUrl must not contain a query string or fragment.", nameof(EndpointClientBaseUrl));
        }

        if (EndpointClientTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(EndpointClientTimeout), "EndpointClientTimeout must be positive.");
        }

        if (EndpointClientMaxBodyBytes is <= 0 or > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(EndpointClientMaxBodyBytes), "EndpointClientMaxBodyBytes must be positive and no greater than int.MaxValue.");
        }

        if (EndpointClientMaxResponseBytes is <= 0 or > int.MaxValue)
        {
            throw new ArgumentOutOfRangeException(nameof(EndpointClientMaxResponseBytes), "EndpointClientMaxResponseBytes must be positive and no greater than int.MaxValue.");
        }

        if (EndpointClientRetryCount < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(EndpointClientRetryCount), "EndpointClientRetryCount must not be negative.");
        }

        if (EndpointClientRetryDelay < TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(EndpointClientRetryDelay), "EndpointClientRetryDelay must not be negative.");
        }

        if (MaxDepth <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxDepth), "MaxDepth must be positive.");
        }

        if (InvocationTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(InvocationTimeout), "InvocationTimeout must be positive.");
        }

        if (InvocationTimeout.Ticks > FurionPluginInvocationTimeouts.MaximumTimeoutTicks)
        {
            throw new ArgumentOutOfRangeException(nameof(InvocationTimeout), $"InvocationTimeout must not exceed {FurionPluginInvocationTimeouts.MaximumTimeout}.");
        }

        _frozen = true;
    }

    /// <summary>
    /// 创建独立快照
    /// </summary>
    /// <returns>分组配置的副本</returns>
    internal FurionPluginCallOptions Snapshot() => (FurionPluginCallOptions)MemberwiseClone();
}
