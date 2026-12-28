// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Manifest;

/// <summary>
/// 清单副本创建工具
/// </summary>
internal static class FurionPluginManifestCopy
{
    /// <summary>
    /// 复制清单并替换指定字段
    /// </summary>
    /// <param name="source">原清单</param>
    /// <param name="name">替换后的名称，默认空表示沿用原值</param>
    /// <param name="description">替换后的描述，默认空表示沿用原值</param>
    /// <param name="hostAssemblies">替换后的宿主提供程序集，默认空表示沿用原列表</param>
    /// <param name="mapEndpoint">端点映射，默认空表示沿用原端点</param>
    /// <returns>新的清单实例</returns>
    internal static FurionPluginManifest Copy(
        FurionPluginManifest source,
        string? name = null,
        string? description = null,
        IReadOnlyList<string>? hostAssemblies = null,
        Func<FurionPluginEndpoint, FurionPluginEndpoint>? mapEndpoint = null)
    {
        return new FurionPluginManifest
        {
            Schema = source.Schema,
            Id = source.Id,
            Name = name ?? source.Name,
            Version = source.Version,
            TargetFurionVersion = source.TargetFurionVersion,
            PackageSha256 = source.PackageSha256,
            Description = description ?? source.Description,
            Author = source.Author,
            Company = source.Company,
            Contact = source.Contact,
            License = source.License,
            Repository = source.Repository,
            Homepage = source.Homepage,
            Icon = source.Icon,
            Dependencies = source.Dependencies,
            NuGetPackages = source.NuGetPackages,
            Entry = source.Entry,
            Shape = source.Shape,
            IsSystem = source.IsSystem,
            Endpoints = mapEndpoint is null ? source.Endpoints : [.. source.Endpoints.Select(mapEndpoint)],
            Frontend = source.Frontend,
            Home = source.Home,
            MountAt = source.MountAt,
            Signature = source.Signature,
            Licensing = source.Licensing,
            SharedContracts = source.SharedContracts,
            HostAssemblies = hostAssemblies ?? source.HostAssemblies,
            AdministrationContracts = source.AdministrationContracts,
            TargetFrameworks = source.TargetFrameworks,
            Process = source.Process,
            Extensions = source.Extensions,
            Tags = source.Tags
        };
    }

    /// <summary>
    /// 复制端点并替换指定字段
    /// </summary>
    /// <param name="source">原端点</param>
    /// <param name="permission">替换后的权限标识，默认空表示沿用原值</param>
    /// <param name="description">替换后的描述，默认空表示沿用原值</param>
    /// <returns>新的端点实例</returns>
    internal static FurionPluginEndpoint CopyEndpoint(
        FurionPluginEndpoint source,
        string? permission = null,
        string? description = null)
    {
        return new FurionPluginEndpoint
        {
            Method = source.Method,
            Path = source.Path,
            Description = description ?? source.Description,
            Permission = permission ?? source.Permission,
            Handler = source.Handler,
            File = source.File,
            Text = source.Text,
            ContentType = source.ContentType,
            Anonymous = source.Anonymous,
            Integrity = source.Integrity,
            InteropOnly = source.InteropOnly,
            Tags = source.Tags,
            InteropCallers = source.InteropCallers,
            Realms = source.Realms
        };
    }
}
