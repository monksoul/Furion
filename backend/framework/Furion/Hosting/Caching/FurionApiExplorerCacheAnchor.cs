// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime;
using Microsoft.AspNetCore.Mvc.ApiExplorer;

namespace Furion.Hosting.Caching;

/// <summary>
/// 清空 MVC 的接口描述缓存
/// </summary>
internal sealed class FurionApiExplorerCacheAnchor : IFurionCacheAnchor
{
    /// <inheritdoc />
    /// <exception cref="ArgumentNullException">上下文为空时抛出</exception>
    public void Evict(FurionCacheEvictionContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Services.GetService<IApiDescriptionGroupCollectionProvider>() is not { } provider)
        {
            return;
        }

        try
        {
            if (!FurionApiDescriptionCache.TryClear(provider, out var missingTarget))
            {
                context.ReportMissingTarget(missingTarget!);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            context.ReportFailure("api explorer cache clear failed: " + exception.GetType().Name);
        }
    }
}
