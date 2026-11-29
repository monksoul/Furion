// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.AspNetCore.Mvc.ApiExplorer;

namespace Furion.Hosting.Caching;

/// <summary>
/// 读取和清空 MVC 的接口描述缓存
/// </summary>
internal static class FurionApiDescriptionCache
{
    /// <summary>
    /// 接口描述集合字段类型全名
    /// </summary>
    private const string CacheFieldTypeName = "Microsoft.AspNetCore.Mvc.ApiExplorer.ApiDescriptionGroupCollection";

    /// <summary>
    /// 读取缓存的接口描述分组
    /// </summary>
    /// <param name="provider">接口描述集合提供者</param>
    /// <param name="groups">缓存的接口描述分组，没取到时为空集合</param>
    /// <param name="missingTarget">取不到缓存字段时返回的目标名</param>
    /// <returns>定位到缓存字段时返回真</returns>
    internal static bool TryRead(IApiDescriptionGroupCollectionProvider provider, out IReadOnlyList<ApiDescriptionGroup> groups, out string? missingTarget)
    {
        groups = [];
        if (!TryGetField(provider, out var field, out missingTarget))
        {
            return false;
        }

        if (field!.GetValue(provider) is ApiDescriptionGroupCollection collection)
        {
            groups = collection.Items;
        }

        return true;
    }

    /// <summary>
    /// 清空 MVC 的接口描述缓存
    /// </summary>
    /// <param name="provider">接口描述集合提供者</param>
    /// <param name="missingTarget">取不到缓存字段时返回的目标名</param>
    /// <returns>定位到缓存字段并清空时返回真</returns>
    internal static bool TryClear(IApiDescriptionGroupCollectionProvider provider, out string? missingTarget)
    {
        if (!TryGetField(provider, out var field, out missingTarget))
        {
            return false;
        }

        field!.SetValue(provider, null);
        return true;
    }

    /// <summary>
    /// 定位接口描述集合字段
    /// </summary>
    /// <param name="provider">接口描述集合提供者</param>
    /// <param name="field">接口描述集合字段</param>
    /// <param name="missingTarget">取不到缓存字段时返回的目标名</param>
    /// <returns>定位到字段时返回真</returns>
    private static bool TryGetField(IApiDescriptionGroupCollectionProvider provider, out FieldInfo? field, out string? missingTarget)
    {
        field = null;
        missingTarget = null;
        var type = provider.GetType();
        if (!string.Equals(type.FullName, FurionCacheAnchorTargets.ApiDescriptionGroupCollectionProvider, StringComparison.Ordinal))
        {
            missingTarget = FurionCacheAnchorTargets.ApiDescriptionGroupCollectionProvider;
            return false;
        }

        field = type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic)
            .FirstOrDefault(candidate => string.Equals(candidate.FieldType.FullName, CacheFieldTypeName, StringComparison.Ordinal));
        if (field is null || field.IsInitOnly)
        {
            missingTarget = FurionCacheAnchorTargets.ApiDescriptionGroupCollectionProvider + "." + CacheFieldTypeName;
            return false;
        }

        return true;
    }
}
