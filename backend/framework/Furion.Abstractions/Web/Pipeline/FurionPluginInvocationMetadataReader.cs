// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Pipeline;

/// <summary>
/// 插件终端调用限时元数据的读取
/// </summary>
internal static class FurionPluginInvocationMetadataReader
{
    /// <summary>
    /// 读取声明的调用限时
    /// </summary>
    /// <param name="metadata">调用限时元数据，为空时返回空</param>
    /// <returns>声明的调用限时，未声明时为空</returns>
    internal static TimeSpan? ReadTimeout(FurionPluginInvocationMetadataAttribute? metadata) =>
        metadata is { TimeoutSeconds: not 0 } declared ? TimeSpan.FromSeconds(declared.TimeoutSeconds) : null;
}
