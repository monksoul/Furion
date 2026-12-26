// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Web.Endpoints;

namespace Furion.Web.Pipeline;

/// <summary>
/// 插件终端调用限时元数据的校验
/// </summary>
/// <remarks>
/// 插件只能在上限内放宽限时。
/// </remarks>
internal static class FurionPluginInvocationMetadataValidator
{
    /// <summary>
    /// 校验声明的调用限时
    /// </summary>
    /// <param name="metadata">声明的调用限时元数据，为空时直接返回</param>
    /// <param name="maximumTimeout">插件单次调用限时的上限</param>
    /// <exception cref="FurionPluginEndpointTimeoutException">限时非正或超过上限时抛出</exception>
    internal static void Validate(FurionPluginInvocationMetadataAttribute? metadata, TimeSpan maximumTimeout)
    {
        if (metadata is null)
        {
            return;
        }

        if (FurionPluginInvocationMetadataReader.ReadTimeout(metadata) is not { } timeout)
        {
            return;
        }

        if (timeout <= TimeSpan.Zero)
        {
            throw new FurionPluginEndpointTimeoutException($"The plugin invocation timeout must be positive; got {timeout}.");
        }

        if (timeout > maximumTimeout)
        {
            throw new FurionPluginEndpointTimeoutException($"The plugin invocation timeout {timeout} exceeds the maximum allowed {maximumTimeout}.");
        }
    }
}
