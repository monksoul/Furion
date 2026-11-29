// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules.Activation;
using Furion.Web.Endpoints;

namespace Furion.Web.Pipeline;

/// <summary>
/// 判定一次请求是否归属某个插件
/// </summary>
/// <remarks>
/// 插件端点必须带同一个插件的归属元数据，大脑端点不带归属，插件中间件不运行。
/// 没有命中端点时按路径前缀归属，静态资源与未匹配路径照此处理。
/// </remarks>
internal static class FurionPluginPipelineMatcher
{
    /// <summary>
    /// 按请求解析归属插件的中间件登记项
    /// </summary>
    /// <param name="context">HTTP 上下文</param>
    /// <param name="table">插件中间件登记表</param>
    /// <param name="entry">命中的登记项，不归属插件时为空</param>
    /// <returns>请求归属某个插件时返回真</returns>
    /// <exception cref="ArgumentNullException">上下文或登记表为空时抛出</exception>
    public static bool TryResolve(HttpContext context, FurionPluginPipelineTable table,
        [MaybeNullWhen(false)] out FurionPluginPipelineTable.Entry entry)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(table);

        entry = null;
        if (!table.TryResolve(context.Request.Path, out var candidate))
        {
            return false;
        }

        var endpoint = context.GetEndpoint();
        if (endpoint is not null)
        {
            var metadata = endpoint.Metadata.GetMetadata<FurionPluginEndpointMetadata>();
            if (metadata is null || !string.Equals(metadata.PluginId, candidate.PluginId, StringComparison.Ordinal))
            {
                return false;
            }
        }

        entry = candidate;
        return true;
    }
}
