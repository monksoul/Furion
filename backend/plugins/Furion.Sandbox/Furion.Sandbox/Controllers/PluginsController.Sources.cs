// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Hosting;
using Furion.Plugins.Dependency;
using Furion.Plugins.Feeds;
using Furion.Plugins.Registry;
using Furion.Sandbox.Models;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Buffers;

namespace Furion.Sandbox.Controllers;

/// <summary>
/// 插件管理控制器的插件包源操作
/// </summary>
/// <remarks>
/// 源配置读写需要插件查看或管理权限。
/// 从源安装与升级复用上传安装的信任确认流程。
/// </remarks>
public sealed partial class PluginsController
{
    /// <summary>
    /// 列出全部插件包源
    /// </summary>
    /// <returns>源行数组，管理面不可用时返回 503</returns>
    [HttpGet("sources")]
    public IActionResult ListSources()
    {
        if (_feedAdministration is null)
        {
            return new StatusCodeResult(StatusCodes.Status503ServiceUnavailable);
        }

        var rows = _feedAdministration.Sources
            .Select(static source => new FurionSandboxFeedSourceRow(source.Id, source.Name, source.Kind, source.Location, source.Enabled))
            .ToArray();
        return new OkObjectResult(rows);
    }

    /// <summary>
    /// 添加插件包源
    /// </summary>
    /// <param name="request">源信息</param>
    /// <returns>新增的源，管理面不可用时返回 503</returns>
    [HttpPost("sources")]
    [Consumes("application/json")]
    [FurionPermission(FurionSandboxPermissions.ManagePlugins, "Manage plugins")]
    public IActionResult AddSource([FromBody] FurionSandboxFeedSourceRequest request)
    {
        if (_feedAdministration is null)
        {
            return new StatusCodeResult(StatusCodes.Status503ServiceUnavailable);
        }

        if (request?.Name is null || request.Location is null)
        {
            return new BadRequestResult();
        }

        Audit("source-add", request.Location);
        var source = _feedAdministration.AddSource(request.Name, request.Location, request.Enabled ?? true);
        return new OkObjectResult(new FurionSandboxFeedSourceRow(source.Id, source.Name, source.Kind, source.Location, source.Enabled));
    }

    /// <summary>
    /// 更新插件包源
    /// </summary>
    /// <param name="id">源标识</param>
    /// <param name="request">源信息</param>
    /// <returns>更新后的源，管理面不可用时返回 503</returns>
    [HttpPut("sources/{id}")]
    [Consumes("application/json")]
    [FurionPermission(FurionSandboxPermissions.ManagePlugins, "Manage plugins")]
    public IActionResult UpdateSource(string id, [FromBody] FurionSandboxFeedSourceRequest request)
    {
        if (_feedAdministration is null)
        {
            return new StatusCodeResult(StatusCodes.Status503ServiceUnavailable);
        }

        if (request?.Name is null || request.Location is null)
        {
            return new BadRequestResult();
        }

        Audit("source-update", id);
        var source = _feedAdministration.UpdateSource(id, request.Name, request.Location, request.Enabled ?? true);
        return new OkObjectResult(new FurionSandboxFeedSourceRow(source.Id, source.Name, source.Kind, source.Location, source.Enabled));
    }

    /// <summary>
    /// 移除插件包源
    /// </summary>
    /// <param name="id">源标识</param>
    /// <returns>空内容，管理面不可用时返回 503</returns>
    [HttpDelete("sources/{id}")]
    [FurionPermission(FurionSandboxPermissions.ManagePlugins, "Manage plugins")]
    public IActionResult RemoveSource(string id)
    {
        if (_feedAdministration is null)
        {
            return new StatusCodeResult(StatusCodes.Status503ServiceUnavailable);
        }

        Audit("source-remove", id);
        _feedAdministration.RemoveSource(id);
        return new NoContentResult();
    }

    /// <summary>
    /// 搜索插件包源
    /// </summary>
    /// <param name="q">搜索词，默认空</param>
    /// <param name="sourceId">限定源标识，默认空表示全部启用的源</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>包行数组，管理面不可用时返回 503</returns>
    [HttpGet("sources/search")]
    public async Task<IActionResult> SearchSources([FromQuery] string? q, [FromQuery] string? sourceId, CancellationToken cancellationToken = default)
    {
        if (_feedAdministration is null)
        {
            return new StatusCodeResult(StatusCodes.Status503ServiceUnavailable);
        }

        var packages = await _feedAdministration.SearchAsync(q, sourceId, includePrerelease: true, cancellationToken).ConfigureAwait(false);
        var installed = new Dictionary<string, FurionPluginRecord>(StringComparer.Ordinal);
        foreach (var record in administration.Installed)
        {
            installed[record.PluginId] = record;
        }

        var rows = packages.Select(package => ToFeedPackageRow(package, installed)).ToArray();
        return new OkObjectResult(rows);
    }

    /// <summary>
    /// 读取源里的插件图标
    /// </summary>
    /// <param name="sourceId">源标识</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">版本号</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>图标文件，不存在或不可读时返回 404</returns>
    [HttpGet("sources/{sourceId}/packages/{pluginId}/icon")]
    public async Task<IActionResult> FeedPackageIcon(
        string sourceId,
        string pluginId,
        [FromQuery] string? version,
        CancellationToken cancellationToken = default)
    {
        if (_feedAdministration is null || string.IsNullOrWhiteSpace(pluginId) || string.IsNullOrWhiteSpace(version))
        {
            return new NotFoundResult();
        }

        try
        {
            var icon = await _feedAdministration.OpenIconAsync(sourceId, pluginId, version, cancellationToken).ConfigureAwait(false);
            if (icon is null)
            {
                return new NotFoundResult();
            }

            if (httpContextAccessor.HttpContext is { } context)
            {
                context.Response.Headers["X-Content-Type-Options"] = "nosniff";
                context.Response.Headers["Content-Security-Policy"] = "sandbox";
                context.Response.Headers.CacheControl = "private, max-age=300";
            }

            return new FileContentResult(icon.Content, icon.ContentType);
        }
        catch (Exception exception) when (exception is FurionPluginFeedException or InvalidDataException or IOException)
        {
            return new NotFoundResult();
        }
    }

    /// <summary>
    /// 从源安装插件
    /// </summary>
    /// <param name="sourceId">源标识</param>
    /// <param name="request">插件标识与版本</param>
    /// <param name="approve">是否批准不受信作者并重试</param>
    /// <param name="allowUnsigned">是否对本次安装显式放行未签名包</param>
    /// <param name="overrideReservedIdentity">是否对保留身份冲突显式强制并重试</param>
    /// <param name="confirmSystem">是否允许替换已安装的系统级插件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本次安装链</returns>
    [HttpPost("sources/{sourceId}/install")]
    [Consumes("application/json")]
    [FurionPermission(FurionSandboxPermissions.InstallPlugins, "Install plugins")]
    public async Task<IActionResult> InstallFromSource(
        string sourceId,
        [FromBody] FurionSandboxFeedPackageRequest request,
        [FromQuery] bool approve,
        [FromQuery] bool allowUnsigned,
        [FromQuery] bool overrideReservedIdentity,
        [FromQuery] bool confirmSystem,
        CancellationToken cancellationToken = default)
    {
        if (_feedAdministration is null)
        {
            return new StatusCodeResult(StatusCodes.Status503ServiceUnavailable);
        }

        if (request?.PluginId is null
            || request.Version is null
            || string.IsNullOrWhiteSpace(request.PluginId)
            || string.IsNullOrWhiteSpace(request.Version))
        {
            return new BadRequestResult();
        }

        if (!CanUsePrivilegedOverrides(allowUnsigned, overrideReservedIdentity, confirmSystem))
        {
            return new StatusCodeResult(StatusCodes.Status403Forbidden);
        }

        Audit("source-install", sourceId + ":" + request.PluginId);
        await using var package = await SpoolSourcePackageAsync(sourceId, request.PluginId, request.Version, cancellationToken).ConfigureAwait(false);
        if (package is null)
        {
            return PackageTooLarge();
        }

        return await HandleSpooledPackageAsync(
            httpContextAccessor.HttpContext?.User,
            package,
            approve,
            overrideReservedIdentity,
            identityOverridden => new FurionInstallOptions
            {
                ActivateAfterInstall = true,
                ReplaceExisting = false,
                AllowUnsigned = allowUnsigned,
                AllowSystem = confirmSystem,
                OverrideReservedIdentity = identityOverridden,
                AuditOperator = OperatorName
            },
            administration.InstallAsync,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 从源升级插件
    /// </summary>
    /// <param name="sourceId">源标识</param>
    /// <param name="request">插件标识与版本</param>
    /// <param name="allowDowngrade">是否允许降级到更低版本</param>
    /// <param name="allowUnsigned">是否对本次升级显式放行未签名包</param>
    /// <param name="approve">是否先批准不受信作者再重试一次</param>
    /// <param name="overrideReservedIdentity">是否对保留身份冲突显式强制并重试</param>
    /// <param name="confirmSystem">是否允许升级已安装的系统级插件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本次升级链</returns>
    [HttpPost("sources/{sourceId}/upgrade")]
    [Consumes("application/json")]
    [FurionPermission(FurionSandboxPermissions.UpgradePlugins, "Upgrade plugins")]
    public async Task<IActionResult> UpgradeFromSource(
        string sourceId,
        [FromBody] FurionSandboxFeedPackageRequest request,
        [FromQuery] bool allowDowngrade,
        [FromQuery] bool allowUnsigned,
        [FromQuery] bool approve,
        [FromQuery] bool overrideReservedIdentity,
        [FromQuery] bool confirmSystem,
        CancellationToken cancellationToken = default)
    {
        if (_feedAdministration is null)
        {
            return new StatusCodeResult(StatusCodes.Status503ServiceUnavailable);
        }

        if (request?.PluginId is null
            || request.Version is null
            || string.IsNullOrWhiteSpace(request.PluginId)
            || string.IsNullOrWhiteSpace(request.Version))
        {
            return new BadRequestResult();
        }

        if (!CanUsePrivilegedOverrides(allowUnsigned, overrideReservedIdentity, confirmSystem))
        {
            return new StatusCodeResult(StatusCodes.Status403Forbidden);
        }

        Audit("source-upgrade", sourceId + ":" + request.PluginId);
        await using var package = await SpoolSourcePackageAsync(sourceId, request.PluginId, request.Version, cancellationToken).ConfigureAwait(false);
        if (package is null)
        {
            return PackageTooLarge();
        }

        return await HandleSpooledPackageAsync(
            httpContextAccessor.HttpContext?.User,
            package,
            approve,
            overrideReservedIdentity,
            identityOverridden => new FurionInstallOptions
            {
                AllowDowngrade = allowDowngrade,
                AllowUnsigned = allowUnsigned,
                AllowSystem = confirmSystem,
                OverrideReservedIdentity = identityOverridden,
                AuditOperator = OperatorName
            },
            administration.UpgradeAsync,
            cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 把源里的插件包复制到有界临时文件
    /// </summary>
    /// <param name="sourceId">源标识</param>
    /// <param name="pluginId">插件标识</param>
    /// <param name="version">版本号</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>回到起点的临时文件流，超过上传上限时为空</returns>
    private async Task<FileStream?> SpoolSourcePackageAsync(
        string sourceId,
        string pluginId,
        string version,
        CancellationToken cancellationToken)
    {
        await using var source = await _feedAdministration!.OpenPackageAsync(sourceId, pluginId, version, cancellationToken).ConfigureAwait(false);
        var spool = CreateSpoolStream(out _);
        var buffer = ArrayPool<byte>.Shared.Rent(81920);
        try
        {
            long total = 0;
            int read;
            while ((read = await source.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken).ConfigureAwait(false)) > 0)
            {
                total += read;
                if (total > _maxPackageUploadBytes)
                {
                    await spool.DisposeAsync().ConfigureAwait(false);
                    return null;
                }

                await spool.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }

            spool.Position = 0;
            return spool;
        }
        catch
        {
            await spool.DisposeAsync().ConfigureAwait(false);
            throw;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// 把源里的包映射为列表行
    /// </summary>
    /// <param name="package">源包</param>
    /// <param name="installed">已安装插件表</param>
    /// <returns>列表行</returns>
    private static FurionSandboxFeedPackageRow ToFeedPackageRow(
        FurionPluginFeedPackage package,
        Dictionary<string, FurionPluginRecord> installed)
    {
        var installedRecord = installed.GetValueOrDefault(package.PluginId);
        var installedVersion = installedRecord?.Manifest.Version;
        var upgradeAvailable = installedVersion is not null
            && FurionSemanticVersion.TryParse(package.LatestVersion, out var latest)
            && FurionSemanticVersion.TryParse(installedVersion, out var current)
            && latest.CompareTo(current) > 0;
        var versions = package.Versions
            .Select(static version => new FurionSandboxFeedVersionRow(
                version.Version,
                version.PublishedAtUtc,
                version.Sha256,
                version.SizeBytes,
                version.Yanked,
                version.TargetFurionVersion,
                version.Signed,
                version.Signer))
            .ToArray();
        return new FurionSandboxFeedPackageRow(
            package.SourceId,
            package.SourceName,
            package.PluginId,
            package.Name,
            package.Description,
            package.Author,
            package.License,
            package.Tags,
            package.LatestVersion,
            versions,
            package.IconUrl,
            package.Homepage,
            installedRecord is not null,
            installedVersion,
            upgradeAvailable,
            package.Company,
            package.Repository,
            package.HasIcon);
    }
}
