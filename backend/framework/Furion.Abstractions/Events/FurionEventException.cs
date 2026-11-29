// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Events;

/// <summary>
/// 事件总线操作失败时抛出的异常
/// </summary>
/// <remarks>
/// 归属指消息算在哪个插件与哪个租户名下，只能由框架解析后绑定。
/// 稳定错误码发布后不再更改，调用方可以按错误码分支处理。
/// </remarks>
public sealed class FurionEventException : FurionException
{
    /// <summary>
    /// 通用操作失败错误码
    /// </summary>
    public const string OperationFailedCode = "event.operation_failed";

    /// <summary>
    /// 归属伪造错误码
    /// </summary>
    public const string AttributionDeniedCode = "event.attribution_denied";

    /// <summary>
    /// 分区超限错误码
    /// </summary>
    public const string PartitionFullCode = "event.partition_full";

    /// <summary>
    /// 分区重入错误码
    /// </summary>
    public const string PartitionReentrantCode = "event.partition_reentrant";

    /// <summary>
    /// 插件发布宿主专属事件的错误码
    /// </summary>
    public const string HostOnlyPublisherCode = "event.host_only_publisher";

    /// <summary>
    /// 租户归属伪造错误码
    /// </summary>
    public const string TenantAttributionDeniedCode = "event.tenant_attribution_denied";

    /// <summary>
    /// 发布深度超限错误码
    /// </summary>
    public const string PublishDepthExceededCode = "event.publish_depth_exceeded";

    /// <summary>
    /// 用通用错误码初始化事件总线异常
    /// </summary>
    /// <param name="message">异常的英文描述</param>
    public FurionEventException(string message) : base(OperationFailedCode, message)
    {
    }

    /// <summary>
    /// 用指定错误码初始化事件总线异常
    /// </summary>
    /// <param name="code">稳定错误码</param>
    /// <param name="message">异常的英文描述</param>
    private FurionEventException(string code, string message) : base(code, message)
    {
    }

    /// <summary>
    /// 自报插件标识与解析到的标识不一致
    /// </summary>
    /// <remarks>
    /// 归属只能由框架解析后绑定，调用方不能自报。
    /// </remarks>
    /// <param name="declared">调用方自报的插件标识</param>
    /// <param name="resolved">解析器绑定的真实插件标识</param>
    /// <returns>事件总线异常</returns>
    public static FurionEventException AttributionDenied(string declared, string resolved) => new(AttributionDeniedCode, $"The declared plugin id '{declared}' does not match the resolved identity '{resolved}'. Attribution is bound by the resolver and can never be self-reported.");

    /// <summary>
    /// 自报租户标识与解析到的租户不一致
    /// </summary>
    /// <remarks>
    /// 租户维度只能由框架解析后绑定，调用方不能自报。
    /// </remarks>
    /// <param name="declared">调用方自报的租户标识</param>
    /// <param name="resolved">解析器绑定的真实租户标识</param>
    /// <returns>事件总线异常</returns>
    public static FurionEventException TenantDenied(string declared, string resolved) => new(TenantAttributionDeniedCode, $"The declared tenant '{declared}' does not match the resolved tenant '{resolved}'. The tenant dimension is bound by the resolver and can never be self-reported.");

    /// <summary>
    /// 处理器内再次向同一分区有序发布
    /// </summary>
    /// <remarks>
    /// 同一分区串行投递，处理器再向本分区发布会永久等待。
    /// 这类发布在入队前直接拒绝，调用方应改用无序发布或换一个分区键。
    /// </remarks>
    /// <param name="partitionKey">分区键</param>
    /// <returns>事件总线异常</returns>
    public static FurionEventException PartitionReentrant(string partitionKey) => new(PartitionReentrantCode, $"Partition '{partitionKey}' is already delivering in the current call chain. Ordered publishing to the same partition would deadlock; publish unordered or use another partition key.");

    /// <summary>
    /// 分区内执行中的事件数达到上界
    /// </summary>
    /// <remarks>
    /// 达到上界的事件被直接拒绝，不会排队等待。
    /// </remarks>
    /// <param name="partitionKey">分区键，同一个键上的事件按顺序处理</param>
    /// <param name="limit">分区内允许的执行中事件数上界</param>
    /// <returns>事件总线异常</returns>
    public static FurionEventException PartitionFull(string partitionKey, int limit) => new(PartitionFullCode, $"Partition '{partitionKey}' reached the in-flight limit of {limit}. The event was rejected instead of being queued; raise FurionEventOptions.MaxPartitionQueueDepth to allow more.");

    /// <summary>
    /// 插件试图发布只允许大脑发布的系统事件
    /// </summary>
    /// <remarks>
    /// 插件状态事件只能由大脑发布，订阅方收到后才清理资源。
    /// </remarks>
    /// <param name="eventTypeName">事件类型全名</param>
    /// <param name="publisherPluginId">发布方插件标识</param>
    /// <returns>事件总线异常</returns>
    public static FurionEventException HostOnlyPublisher(string eventTypeName, string publisherPluginId) => new(HostOnlyPublisherCode, $"Plugin '{publisherPluginId}' attempted to publish the host-only event '{eventTypeName}'. System lifecycle events are published by the brain only; plugins cannot announce another plugin's state change.");

    /// <summary>
    /// 同一条调用链发布深度超过上界
    /// </summary>
    /// <param name="eventTypeName">事件类型全名</param>
    /// <param name="maxDepth">发布深度上界</param>
    /// <returns>事件总线异常</returns>
    public static FurionEventException PublishDepthExceeded(string eventTypeName, int maxDepth) => new(PublishDepthExceededCode, $"Publishing event '{eventTypeName}' exceeded the maximum publish depth of {maxDepth} in the current call chain. A handler that republishes events recursively is rejected; raise FurionEventOptions.MaxPublishDepth only for legitimately deep chains.");
}
