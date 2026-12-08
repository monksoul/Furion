// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Health;
using Furion.Hosting;
using Furion.Mvc;
using Furion.Plugins.Identity;
using Furion.Plugins.Manifest;
using Furion.Plugins.Manifest.Localization;
using Furion.Plugins.Packaging;
using Furion.Plugins.Registry;
using Furion.Plugins.Scope;
using Furion.Sandbox.Localization;
using Furion.Sandbox.Models;
using Furion.Sandbox.Security;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using System.Buffers;
using System.Security.AccessControl;
using System.Security.Claims;

namespace Furion.Sandbox.Controllers;

/// <summary>
/// 插件管理控制器
/// </summary>
/// <remarks>
/// 公开地址由大脑按挂载槽拼接前缀。
/// 全部动作按短码声明权限，完整权限码由大脑按插件标识拼接。
/// 变更动作写管理审计日志。
/// </remarks>
/// <param name="administration">插件管理面</param>
/// <param name="manifestLocalizer">清单多语言解析器</param>
/// <param name="httpContextAccessor">HTTP 上下文访问器</param>
/// <param name="options">大脑配置，默认空时上传上限为 0</param>
/// <param name="loggerFactory">日志工厂，默认空时不写管理审计</param>
/// <param name="identity">管理控制台插件身份，默认空时不放行受信作者</param>
/// <param name="auditStore">管理操作审计存储，默认空时审计查询返回 503</param>
[FurionController]
[FurionSandboxAudit]
[Route("plugins")]
[FurionPermission(FurionSandboxPermissions.ViewPlugins, "View plugins")]
public sealed partial class PluginsController(IFurionPluginAdministration administration, IFurionManifestLocalizer manifestLocalizer, IHttpContextAccessor httpContextAccessor, FurionOptions? options = null, ILoggerFactory? loggerFactory = null, IFurionPluginIdentity? identity = null, FurionSandboxAuditStore? auditStore = null)
{
    /// <summary>
    /// 管理审计日志
    /// </summary>
    private readonly ILogger? _audit = loggerFactory?.CreateLogger("Furion.Sandbox.Administration.Audit");

    /// <summary>
    /// 当前 HTTP 请求
    /// </summary>
    private HttpRequest? CurrentRequest => httpContextAccessor.HttpContext?.Request;

    /// <summary>
    /// 插件包上传字节上限
    /// </summary>
    /// <remarks>
    /// 大脑配置为空时按 0 失败关闭，不回退到 100 MB 默认上限。
    /// </remarks>
    private readonly long _maxPackageUploadBytes = options?.PluginHost.MaxPackageSizeBytes ?? 0;

    /// <summary>
    /// 记录一次管理变更的操作者
    /// </summary>
    /// <remarks>
    /// 动作、目标与操作者写日志前清洗控制字符并限长。
    /// </remarks>
    /// <param name="action">动作名</param>
    /// <param name="target">目标插件标识、作者指纹或动作参数，默认空</param>
    private void Audit(string action, string? target = null)
        => _audit?.LogInformation(
            "Plugin administration {Action} on {Target} by operator {Operator}.",
            SanitizeAuditText(action),
            SanitizeAuditText(target ?? "request"),
            SanitizeAuditText(OperatorName ?? "unknown"));

    /// <summary>
    /// 清洗审计文本里的控制字符并限长
    /// </summary>
    /// <remarks>
    /// 日志只写清洗后的客户端可控文本。
    /// </remarks>
    /// <param name="value">原始文本</param>
    /// <returns>去掉控制字符并截断后的文本</returns>
    private static string SanitizeAuditText(string? value)
        => FurionSandboxAuditStore.SanitizeText(string.IsNullOrEmpty(value) ? "unknown" : value);

    /// <summary>
    /// 判断当前用户是否有批准受信作者的权限
    /// </summary>
    /// <remarks>
    /// 批准作者需要独立的信任权限，安装权限不包含信任权限。
    /// 持有 <c>plugins.trust</c>、<c>plugins.manage</c>、任一层父级 <c>manage</c> 或通配 <c>*</c> 才算有信任权限。
    /// 匹配规则与身份域权限匹配器一致。
    /// </remarks>
    /// <param name="user">当前用户</param>
    /// <param name="pluginId">管理控制台插件标识</param>
    /// <returns>有批准权限返回真</returns>
    internal static bool HasTrustPermission(ClaimsPrincipal? user, string? pluginId)
    {
        if (user?.Identity?.IsAuthenticated != true || string.IsNullOrWhiteSpace(pluginId))
        {
            return false;
        }

        return HasPermission(user, FurionPluginNamespaces.Prefix(pluginId, FurionSandboxPermissions.TrustAuthors))
            || HasPermission(user, FurionPluginNamespaces.Prefix(pluginId, FurionSandboxPermissions.ManagePlugins));
    }

    /// <summary>
    /// 判断主体是否持有目标权限
    /// </summary>
    /// <remarks>
    /// 与身份域权限匹配规则一致，精确匹配、通配或任一层父级 <c>manage</c>。
    /// </remarks>
    /// <param name="user">当前用户</param>
    /// <param name="requiredPermission">目标权限完整码</param>
    /// <returns>持有目标权限返回真</returns>
    private static bool HasPermission(ClaimsPrincipal user, string requiredPermission)
    {
        var granted = user.FindAll(FurionDefaults.PermissionClaimType).Select(static claim => claim.Value).ToArray();
        if (granted.Contains(FurionDefaults.WildcardPermission) || granted.Contains(requiredPermission))
        {
            return true;
        }

        for (var index = requiredPermission.LastIndexOf('.'); index > 0; index = requiredPermission.LastIndexOf('.', index - 1))
        {
            if (granted.Contains(string.Concat(requiredPermission.AsSpan(0, index), ".manage")))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 单独记录一条内联批准受信作者审计
    /// </summary>
    /// <remarks>
    /// 安装/升级上传里的内联批准会再补一条独立审计，便于按指纹追溯。
    /// </remarks>
    /// <param name="fingerprint">作者公钥指纹</param>
    private void RecordTrustApprovalAudit(string fingerprint)
    {
        _ = auditStore?.Record(new FurionSandboxAuditEntry(
            DateTimeOffset.UtcNow,
            OperatorName ?? "unknown",
            "Plugins.ApproveTrustedAuthor",
            fingerprint,
            FurionSandboxAuditStore.SucceededOutcome,
            StatusCodes.Status200OK,
            httpContextAccessor.HttpContext?.TraceIdentifier));
    }

    /// <summary>
    /// 判断强制放行选项是否已获授权
    /// </summary>
    /// <param name="allowUnsigned">是否放行未签名包</param>
    /// <param name="overrideReservedIdentity">是否强制放行保留身份</param>
    /// <param name="confirmSystem">是否允许改动系统级插件</param>
    /// <returns>无强制选项或已有受信作者权限时返回真</returns>
    private bool CanUsePrivilegedOverrides(bool allowUnsigned, bool overrideReservedIdentity, bool confirmSystem)
        => (!allowUnsigned && !overrideReservedIdentity && !confirmSystem)
            || HasTrustPermission(httpContextAccessor.HttpContext?.User, identity?.PluginId);

    /// <summary>
    /// 校验上传包大小，超过上限返回 413
    /// </summary>
    /// <param name="request">当前 HTTP 请求</param>
    /// <returns>超限时返回 413，否则为空</returns>
    private IActionResult? RejectOversizedPackage(HttpRequest request)
    {
        if (request.ContentLength is { } length && length > _maxPackageUploadBytes)
        {
            return new ContentResult
            {
                StatusCode = StatusCodes.Status413PayloadTooLarge,
                Content = $"The plugin package is too large ({length} bytes). The limit is {_maxPackageUploadBytes} bytes."
            };
        }

        return null;
    }

    /// <summary>
    /// 按配置限制上传大小
    /// </summary>
    /// <param name="request">当前 HTTP 请求</param>
    /// <returns>超限时返回 413，否则为空</returns>
    private IActionResult? PreparePackageUpload(HttpRequest request)
    {
        var oversized = RejectOversizedPackage(request);
        if (oversized is not null)
        {
            return oversized;
        }

        if (request.HttpContext.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } bodySize)
        {
            bodySize.MaxRequestBodySize = _maxPackageUploadBytes;
        }

        return null;
    }

    /// <summary>
    /// 创建仅当前账号可读写的上传暂存流
    /// </summary>
    /// <remarks>
    /// 访问规则在文件创建时一次生效，其他账号读不到写入中的插件包。
    /// 流关闭时删除文件。
    /// </remarks>
    /// <param name="path">暂存文件完整路径</param>
    /// <returns>上传暂存流</returns>
    /// <exception cref="InvalidOperationException">取不到当前身份的安全标识符时抛出</exception>
    internal static FileStream CreateSpoolStream(out string path)
    {
        path = Path.Combine(Path.GetTempPath(), "furion-upload-" + Guid.NewGuid().ToString("N") + ".tmp");
        return OpenSpoolStream(path);
    }

    /// <summary>
    /// 按指定路径创建仅当前账号可读写的暂存流
    /// </summary>
    /// <param name="path">暂存文件完整路径</param>
    /// <returns>上传暂存流</returns>
    /// <exception cref="InvalidOperationException">取不到当前身份的安全标识符时抛出</exception>
    private static FileStream OpenSpoolStream(string path)
    {
        if (OperatingSystem.IsWindows())
        {
            return new FileInfo(path).Create(FileMode.CreateNew,
                FileSystemRights.FullControl,
                FileShare.None,
                81920,
                FileOptions.DeleteOnClose | FileOptions.Asynchronous,
                FurionSandboxOwnerOnlyAcl.Create());
        }

        return new FileStream(path, new FileStreamOptions
        {
            Mode = FileMode.CreateNew,
            Access = FileAccess.ReadWrite,
            Share = FileShare.None,
            BufferSize = 81920,
            Options = FileOptions.DeleteOnClose | FileOptions.Asynchronous,
            UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite
        });
    }

    /// <summary>
    /// 把上传体转储到可回退的临时文件
    /// </summary>
    /// <remarks>
    /// 超限立即停止，不把整包读进内存。
    /// 临时文件随流关闭删除。
    /// </remarks>
    /// <param name="request">当前 HTTP 请求</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>已回到起点的临时文件流，超限时为空</returns>
    /// <exception cref="BadHttpRequestException">请求体超过宿主请求体上限时抛出</exception>
    private async Task<FileStream?> SpoolPackageAsync(HttpRequest request, CancellationToken cancellationToken)
    {
        var stream = CreateSpoolStream(out _);
        var scratch = ArrayPool<byte>.Shared.Rent(81920);
        try
        {
            long total = 0;
            int read;
            while ((read = await request.Body.ReadAsync(scratch.AsMemory(0, scratch.Length), cancellationToken).ConfigureAwait(false)) > 0)
            {
                total += read;
                if (total > _maxPackageUploadBytes)
                {
                    await stream.DisposeAsync().ConfigureAwait(false);
                    return null;
                }

                await stream.WriteAsync(scratch.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }

            stream.Position = 0;
            return stream;
        }
        catch
        {
            await stream.DisposeAsync().ConfigureAwait(false);
            throw;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(scratch);
        }
    }

    /// <summary>
    /// 插件包超限响应
    /// </summary>
    /// <returns>413 响应</returns>
    private ContentResult PackageTooLarge() => new()
    {
        StatusCode = StatusCodes.Status413PayloadTooLarge,
        Content = $"The plugin package exceeds the limit of {_maxPackageUploadBytes} bytes."
    };

    /// <summary>
    /// 当前已认证操作者名，写进管理审计日志
    /// </summary>
    private string? OperatorName => httpContextAccessor.HttpContext?.User?.Identity?.Name;

    /// <summary>
    /// 请求语言
    /// </summary>
    /// <remarks>
    /// 查询串显式指定优先，其次宿主原生请求本地化，最后回退 <c>Accept-Language</c>。
    /// </remarks>
    private string? RequestCulture
    {
        get
        {
            var context = httpContextAccessor.HttpContext;
            var explicitCulture = FurionSandboxRequestCulture.ResolveExplicitCulture(context?.Request.Query);
            if (explicitCulture is not null)
            {
                return explicitCulture;
            }

            var localized = context?.Features.Get<IRequestCultureFeature>()?.RequestCulture.UICulture.Name;
            if (!string.IsNullOrWhiteSpace(localized))
            {
                return localized;
            }

            var header = context?.Request.Headers.AcceptLanguage.ToString();
            if (string.IsNullOrWhiteSpace(header))
            {
                return null;
            }

            return FurionSandboxRequestCulture.SelectCultureFromAcceptLanguage(header);
        }
    }

    /// <summary>
    /// 按请求语言解析插件清单的展示字段
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <returns>本地化后的清单</returns>
    private FurionPluginManifest Localize(FurionPluginRecord record) =>
        manifestLocalizer.Resolve(record.InstallPath, record.Manifest, RequestCulture);

    /// <summary>
    /// 列出运行面插件
    /// </summary>
    /// <remarks>
    /// 合并安装账本与运行快照，含开发模式插件。
    /// </remarks>
    /// <returns>插件列表，不分页</returns>
    [HttpGet]
    public IActionResult List()
    {
        var installedRecords = administration.Installed;
        var runningRecords = administration.Running;
        var installed = installedRecords.Select(static record => record.PluginId).ToHashSet(StringComparer.Ordinal);
        var running = runningRecords.ToDictionary(static record => record.PluginId, StringComparer.Ordinal);
        var rows = installedRecords
            .Select(record => running.GetValueOrDefault(record.PluginId, record))
            .Concat(running.Values.Where(record => !installed.Contains(record.PluginId)))
            .OrderBy(static record => record.PluginId, StringComparer.Ordinal)
            .Select(record => ToRow(record, Localize(record), installed.Contains(record.PluginId)))
            .ToArray();
        return new OkObjectResult(new FurionSandboxPluginListResult(rows));
    }

    /// <summary>
    /// 查询管理操作审计
    /// </summary>
    /// <remarks>
    /// 从新到旧返回，最多 500 条。
    /// 审计存储不可用或读取失败时返回 503。
    /// </remarks>
    /// <param name="limit">最多返回条数，默认 100，上限 500</param>
    /// <returns>管理操作审计记录</returns>
    [HttpGet("audits")]
    public IActionResult Audits([FromQuery] int limit = 100)
    {
        if (auditStore is null)
        {
            return new StatusCodeResult(StatusCodes.Status503ServiceUnavailable);
        }

        return auditStore.TryRecent(limit, out var entries)
            ? new OkObjectResult(entries)
            : new StatusCodeResult(StatusCodes.Status503ServiceUnavailable);
    }

    /// <summary>
    /// 列出插件残留诊断
    /// </summary>
    /// <remarks>
    /// 每个插件保留最近一份报告，随宿主重启清空。
    /// </remarks>
    /// <returns>残留报告数组</returns>
    [HttpGet("residue")]
    public IActionResult Residue()
    {
        var rows = administration.UnloadResidues
            .OrderBy(static report => report.PluginId, StringComparer.Ordinal)
            .Select(static report => new FurionSandboxResidueRow(
                report.PluginId,
                ResidueStatusText(report.Status),
                report.StaleBackup,
                [.. report.Leaks.Select(static leak => new FurionSandboxResidueLeakRow(leak.Source, leak.RetainedCount, leak.Recommendation, leak.Detail))],
                [.. report.Probes.Select(static probe => new FurionSandboxResidueProbeRow(probe.Source, ResidueProbeStatusText(probe.Status)))],
                [.. report.SuspectedCauses],
                report.DeepDiagnosisHint))
            .ToArray();
        return new OkObjectResult(rows);
    }

    /// <summary>
    /// 列出待宿主重启后生效的插件操作
    /// </summary>
    /// <remarks>
    /// 卸载与契约条目一直保留到重启。
    /// 升级条目要有安装记录，禁用条目要插件仍为禁用。
    /// </remarks>
    /// <returns>待重启操作数组</returns>
    [HttpGet("pending-restarts")]
    public IActionResult PendingRestarts()
    {
        var rows = administration.PendingRestarts
            .OrderBy(static entry => entry.PluginId, StringComparer.Ordinal)
            .Select(static entry => new FurionSandboxPendingRestartRow(entry.PluginId, entry.Version, entry.Reason))
            .ToArray();
        return new OkObjectResult(rows);
    }

    /// <summary>
    /// 列出待物理清理的插件
    /// </summary>
    /// <remarks>
    /// 目录由启动清扫与周期清扫删除。
    /// </remarks>
    /// <returns>待清理插件数组</returns>
    [HttpGet("pending-cleanup")]
    public IActionResult PendingCleanup()
    {
        var rows = administration.PendingCleanup
            .OrderBy(static pluginId => pluginId, StringComparer.Ordinal)
            .Select(static pluginId => new FurionSandboxPendingCleanupRow(pluginId))
            .ToArray();
        return new OkObjectResult(rows);
    }

    /// <summary>
    /// 列出后台清理的死信
    /// </summary>
    /// <remarks>
    /// 后台清理连续失败到上限后放弃，不再重试。
    /// 残留文件需要人工删除。
    /// </remarks>
    /// <returns>清理死信数组</returns>
    [HttpGet("cleanup-dead-letters")]
    public IActionResult CleanupDeadLetters()
    {
        var rows = administration.AbandonedCleanups
            .OrderBy(static letter => letter.PluginId, StringComparer.Ordinal)
            .Select(static letter => new FurionSandboxCleanupDeadLetterRow(letter.PluginId, letter.Attempts))
            .ToArray();
        return new OkObjectResult(rows);
    }

    /// <summary>
    /// 读取单个插件详情
    /// </summary>
    /// <remarks>
    /// 空集合给空数组，缺失标量给空。
    /// </remarks>
    /// <param name="id">插件标识</param>
    /// <returns>插件详情，没有插件记录为 404</returns>
    [HttpGet("{id}")]
    public IActionResult Detail(string id)
    {
        var record = administration.Find(id);
        if (record is null)
        {
            return new NotFoundResult();
        }

        var installed = administration.Installed.Any(candidate => string.Equals(candidate.PluginId, record.PluginId, StringComparison.Ordinal));
        return new OkObjectResult(ToDetail(record, Localize(record), installed));
    }

    /// <summary>
    /// 读取单个插件的实时健康报告
    /// </summary>
    /// <param name="id">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>插件健康行，插件未运行为 404</returns>
    [HttpGet("{id}/health")]
    [FurionPermission(FurionSandboxPermissions.ViewHealth, "View health")]
    public async Task<IActionResult> Health(string id, CancellationToken cancellationToken)
    {
        var report = await administration.GetHealthAsync(id, cancellationToken).ConfigureAwait(false);
        if (report is null)
        {
            return new NotFoundResult();
        }

        return new OkObjectResult(new FurionSandboxPluginHealthRow(
            report.PluginId,
            report.Report.Status.ToString().ToLowerInvariant(),
            report.CheckedAtUtc,
            report.Report.Entries
                .OrderBy(static entry => entry.Key, StringComparer.Ordinal)
                .Select(static entry => new FurionSandboxPluginHealthCheckRow(
                    entry.Key,
                    entry.Value.Status.ToString().ToLowerInvariant(),
                    entry.Value.Description,
                    entry.Value.Duration.TotalMilliseconds,
                    entry.Value.Tags.Contains(FurionPluginHealthReport.KernelTag)))
                .ToArray()));
    }

    /// <summary>
    /// 处理插件包上传、信任批准与保留身份重试
    /// </summary>
    /// <remarks>
    /// 上传流只转储一次，每次重试回到起点。
    /// 未批准作者或未确认保留身份时回 409，确认后各重试一次。
    /// 需要批准作者但无信任权限时回 403。
    /// </remarks>
    /// <param name="request">当前 HTTP 请求</param>
    /// <param name="approve">是否批准不受信作者并重试</param>
    /// <param name="overrideReservedIdentity">是否对保留身份冲突显式强制并重试</param>
    /// <param name="optionsFactory">按保留身份覆盖状态创建安装选项</param>
    /// <param name="operation">安装或升级操作</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>操作链响应</returns>
    private async Task<IActionResult> HandlePackageUploadAsync(
        HttpRequest? request,
        bool approve,
        bool overrideReservedIdentity,
        Func<bool, FurionInstallOptions> optionsFactory,
        Func<Stream, FurionInstallOptions, CancellationToken, Task<IReadOnlyList<FurionPluginRecord>>> operation,
        CancellationToken cancellationToken)
    {
        if (request is null)
        {
            return new StatusCodeResult(StatusCodes.Status500InternalServerError);
        }

        var oversized = PreparePackageUpload(request);
        if (oversized is not null)
        {
            return oversized;
        }

        FileStream? package;
        try
        {
            package = await SpoolPackageAsync(request, cancellationToken).ConfigureAwait(false);
        }
        catch (BadHttpRequestException exception) when (exception.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            return PackageTooLarge();
        }

        if (package is null)
        {
            return PackageTooLarge();
        }

        await using var upload = package;
        var approved = false;
        var identityOverridden = false;
        while (true)
        {
            upload.Position = 0;
            try
            {
                var chain = await operation(upload, optionsFactory(identityOverridden), cancellationToken).ConfigureAwait(false);
                return new OkObjectResult(FurionSandboxOperationResult.From(chain));
            }
            catch (FurionPluginOperationException exception) when (exception.Details is FurionPackageTrustDenial denial)
            {
                if (!approve || approved)
                {
                    return new ConflictObjectResult(new FurionSandboxTrustDenial(denial.PluginId, denial.Fingerprint, denial.Signer, exception.Code, exception.Message));
                }

                if (!HasTrustPermission(request.HttpContext.User, identity?.PluginId))
                {
                    return new StatusCodeResult(StatusCodes.Status403Forbidden);
                }

                approved = true;
                await administration.ApproveAuthorAsync(denial.Fingerprint, denial.Signer, OperatorName, cancellationToken).ConfigureAwait(false);
                RecordTrustApprovalAudit(denial.Fingerprint);
            }
            catch (FurionPluginOperationException exception) when (exception.Details is FurionReservedIdentityDenial identityDenial)
            {
                if (!overrideReservedIdentity || identityOverridden)
                {
                    return new ConflictObjectResult(new FurionSandboxIdentityDenial(identityDenial.PluginId, identityDenial.Reason, exception.Code, exception.Message));
                }

                identityOverridden = true;
            }
        }
    }

    /// <summary>
    /// 上传插件包安装并激活
    /// </summary>
    /// <remarks>
    /// 请求体即插件包字节，超过上传上限回 413。
    /// 改动系统级插件、强制放行与批准作者需要受信作者权限，否则回 403。
    /// 作者签名不受信时回 409 并带出指纹与署名，保留身份冲突时回 409，确认后各重试一次。
    /// </remarks>
    /// <param name="approve">是否批准不受信作者并重试</param>
    /// <param name="allowUnsigned">是否对本次安装显式放行未签名包</param>
    /// <param name="overrideReservedIdentity">是否对保留身份冲突显式强制并重试</param>
    /// <param name="confirmSystem">是否允许替换已安装的系统级插件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本次安装链</returns>
    [HttpPost]
    [Consumes("application/octet-stream", "application/zip", "application/x-zip-compressed")]
    [FurionPermission(FurionSandboxPermissions.InstallPlugins, "Install plugins")]
    public async Task<IActionResult> Install([FromQuery] bool approve, [FromQuery] bool allowUnsigned, [FromQuery] bool overrideReservedIdentity, [FromQuery] bool confirmSystem, CancellationToken cancellationToken)
    {
        if (!CanUsePrivilegedOverrides(allowUnsigned, overrideReservedIdentity, confirmSystem))
        {
            return new StatusCodeResult(StatusCodes.Status403Forbidden);
        }

        Audit("install", $"allowUnsigned={allowUnsigned};overrideReservedIdentity={overrideReservedIdentity};confirmSystem={confirmSystem}");
        return await HandlePackageUploadAsync(
            CurrentRequest,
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
    /// 列出全部受信作者
    /// </summary>
    /// <remarks>
    /// 合并配置静态受信与运行时批准，按指纹排序。
    /// </remarks>
    /// <returns>受信作者行数组</returns>
    [HttpGet("trusted-authors")]
    public IActionResult TrustedAuthors()
    {
        var rows = administration.TrustedAuthors
            .OrderBy(static entry => entry.Fingerprint, StringComparer.Ordinal)
            .Select(static entry => new FurionSandboxTrustedAuthorRow(entry.Fingerprint, entry.Label, entry.Source, entry.ApprovedBy))
            .ToArray();
        return new OkObjectResult(rows);
    }

    /// <summary>
    /// 批准作者公钥指纹并加入受信库
    /// </summary>
    /// <param name="request">批准请求体，含指纹与可选标签</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>批准后的受信作者行</returns>
    [HttpPost("trusted-authors")]
    [FurionPermission(FurionSandboxPermissions.TrustAuthors, "Manage trusted authors")]
    public async Task<IActionResult> ApproveTrustedAuthor([FromBody] FurionSandboxApproveAuthorRequest request, CancellationToken cancellationToken)
    {
        var fingerprint = request.Fingerprint.ToUpperInvariant();
        Audit("trust-author", fingerprint);
        await administration.ApproveAuthorAsync(fingerprint, request.Label, OperatorName, cancellationToken).ConfigureAwait(false);
        var entry = administration.TrustedAuthors.FirstOrDefault(candidate => string.Equals(candidate.Fingerprint, fingerprint, StringComparison.OrdinalIgnoreCase));
        return entry is null
            ? new NotFoundResult()
            : new OkObjectResult(new FurionSandboxTrustedAuthorRow(entry.Fingerprint, entry.Label, entry.Source, entry.ApprovedBy));
    }

    /// <summary>
    /// 撤销作者公钥指纹
    /// </summary>
    /// <remarks>
    /// 只撤销运行时批准的指纹，配置里声明的受信作者不受影响。
    /// </remarks>
    /// <param name="fingerprint">作者公钥指纹</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>空内容</returns>
    [HttpDelete("trusted-authors/{fingerprint}")]
    [FurionPermission(FurionSandboxPermissions.TrustAuthors, "Manage trusted authors")]
    public async Task<IActionResult> RevokeTrustedAuthor(string fingerprint, CancellationToken cancellationToken)
    {
        if (!IsValidFingerprint(fingerprint))
        {
            var errors = new Dictionary<string, string[]>(StringComparer.Ordinal)
            {
                [nameof(fingerprint)] = ["Fingerprint must contain exactly 64 hexadecimal characters."]
            };
            return new BadRequestObjectResult(new ValidationProblemDetails(errors) { Status = StatusCodes.Status400BadRequest });
        }

        Audit("revoke-trust-author", fingerprint);
        await administration.RevokeAuthorAsync(fingerprint, cancellationToken).ConfigureAwait(false);
        return new NoContentResult();
    }

    /// <summary>
    /// 判断指纹是否为 64 字符十六进制
    /// </summary>
    /// <param name="fingerprint">作者公钥指纹</param>
    /// <returns>格式合法返回真</returns>
    private static bool IsValidFingerprint(string? fingerprint) =>
        fingerprint is { Length: 64 } && fingerprint.All(static character => char.IsAsciiHexDigit(character));

    /// <summary>
    /// 上传插件包升级已安装插件
    /// </summary>
    /// <remarks>
    /// 请求体即插件包字节，超过上传上限回 413。
    /// 改动系统级插件、强制放行与批准作者需要受信作者权限，否则回 403。
    /// 作者签名不受信时回 409 并带出指纹与署名，保留身份冲突时回 409，确认后各重试一次。
    /// </remarks>
    /// <param name="allowDowngrade">是否允许降级到更低版本</param>
    /// <param name="allowUnsigned">是否对本次升级显式放行未签名包</param>
    /// <param name="approve">是否先批准不受信作者再重试一次</param>
    /// <param name="overrideReservedIdentity">是否对保留身份冲突显式强制并重试</param>
    /// <param name="confirmSystem">是否允许升级已安装的系统级插件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本次升级链</returns>
    [HttpPost("upgrade")]
    [Consumes("application/octet-stream", "application/zip", "application/x-zip-compressed")]
    [FurionPermission(FurionSandboxPermissions.UpgradePlugins, "Upgrade plugins")]
    public async Task<IActionResult> Upgrade([FromQuery] bool allowDowngrade, [FromQuery] bool allowUnsigned, [FromQuery] bool approve, [FromQuery] bool overrideReservedIdentity, [FromQuery] bool confirmSystem, CancellationToken cancellationToken)
    {
        if (!CanUsePrivilegedOverrides(allowUnsigned, overrideReservedIdentity, confirmSystem))
        {
            return new StatusCodeResult(StatusCodes.Status403Forbidden);
        }

        Audit("upgrade", $"allowUnsigned={allowUnsigned};overrideReservedIdentity={overrideReservedIdentity};confirmSystem={confirmSystem}");
        return await HandlePackageUploadAsync(
            CurrentRequest,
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
    /// 启用插件
    /// </summary>
    /// <param name="id">插件标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本次启用链</returns>
    [HttpPost("{id}/enable")]
    [FurionPermission(FurionSandboxPermissions.EnablePlugins, "Enable plugins")]
    public async Task<IActionResult> Enable(string id, CancellationToken cancellationToken)
    {
        Audit("enable", id);
        var chain = await administration.EnableAsync(id, cancellationToken).ConfigureAwait(false);
        return new OkObjectResult(FurionSandboxOperationResult.From(chain));
    }

    /// <summary>
    /// 禁用插件
    /// </summary>
    /// <remarks>
    /// 改动系统级插件需要受信作者权限。
    /// </remarks>
    /// <param name="id">插件标识</param>
    /// <param name="confirmSystem">是否允许禁用系统级插件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本次禁用链</returns>
    [HttpPost("{id}/disable")]
    [FurionPermission(FurionSandboxPermissions.DisablePlugins, "Disable plugins")]
    public async Task<IActionResult> Disable(string id, [FromQuery] bool confirmSystem, CancellationToken cancellationToken)
    {
        if (confirmSystem && !CanUsePrivilegedOverrides(allowUnsigned: false, overrideReservedIdentity: false, confirmSystem: confirmSystem))
        {
            return new StatusCodeResult(StatusCodes.Status403Forbidden);
        }

        Audit("disable", id);
        var chain = await administration.DisableAsync(id, new FurionDisableOptions { AllowSystem = confirmSystem }, cancellationToken).ConfigureAwait(false);
        return new OkObjectResult(FurionSandboxOperationResult.From(chain));
    }

    /// <summary>
    /// 重新加载插件
    /// </summary>
    /// <remarks>
    /// 改动系统级插件需要受信作者权限。
    /// </remarks>
    /// <param name="id">插件标识</param>
    /// <param name="confirmSystem">是否允许重载系统级插件</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本次重载链</returns>
    [HttpPost("{id}/reload")]
    [FurionPermission(FurionSandboxPermissions.ReloadPlugins, "Reload plugins")]
    public async Task<IActionResult> Reload(string id, [FromQuery] bool confirmSystem, CancellationToken cancellationToken)
    {
        if (confirmSystem && !CanUsePrivilegedOverrides(allowUnsigned: false, overrideReservedIdentity: false, confirmSystem: confirmSystem))
        {
            return new StatusCodeResult(StatusCodes.Status403Forbidden);
        }

        Audit("reload", id);
        var chain = await administration.ReloadAsync(id, new FurionReloadOptions { AllowSystem = confirmSystem }, cancellationToken).ConfigureAwait(false);
        return new OkObjectResult(FurionSandboxOperationResult.From(chain));
    }

    /// <summary>
    /// 卸载插件
    /// </summary>
    /// <remarks>
    /// 改动系统级插件需要受信作者权限。
    /// </remarks>
    /// <param name="id">插件标识</param>
    /// <param name="confirmSystem">是否允许卸载系统级插件</param>
    /// <param name="removeData">是否一并删除插件数据目录，默认假</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>本次卸载链，依赖者在前</returns>
    /// <exception cref="FurionPluginOperationException">插件不存在、依赖未卸载或改动系统级插件未获授权时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌已触发时抛出</exception>
    [HttpDelete("{id}")]
    [FurionPermission(FurionSandboxPermissions.UninstallPlugins, "Uninstall plugins")]
    public async Task<IActionResult> Uninstall(string id, [FromQuery] bool confirmSystem, [FromQuery] bool removeData = false, CancellationToken cancellationToken = default)
    {
        if (confirmSystem && !CanUsePrivilegedOverrides(allowUnsigned: false, overrideReservedIdentity: false, confirmSystem: confirmSystem))
        {
            return new StatusCodeResult(StatusCodes.Status403Forbidden);
        }

        Audit("uninstall", id);
        var chain = await administration.UninstallAsync(id, new FurionUninstallOptions { AllowSystem = confirmSystem, RemoveData = removeData }, cancellationToken).ConfigureAwait(false);
        return new OkObjectResult(FurionSandboxOperationResult.From(chain, "uninstalling"));
    }

    /// <summary>
    /// 把插件记录映射为列表行
    /// </summary>
    /// <remarks>
    /// 只有已启用的插件返回公开地址与图标地址，未启用、禁用或失败时这两项为空。
    /// </remarks>
    /// <param name="record">插件记录</param>
    /// <param name="manifest">本地化后的清单</param>
    /// <param name="installed">是否来自安装账本</param>
    /// <returns>列表行</returns>
    private FurionSandboxPluginRow ToRow(FurionPluginRecord record, FurionPluginManifest manifest, bool installed)
    {
        var enabled = record.State == FurionPluginState.Enabled;
        string? publicPath = null;
        if (enabled)
        {
            try
            {
                publicPath = administration.GetPublicPrefix(record.PluginId);
            }
            catch (FurionPluginNotFoundException)
            {
            }
        }

        return new(
            record.PluginId,
            manifest.Name,
            manifest.Version,
            StateText(record),
            installed ? "installed" : "developer",
            manifest.MountAt.ToString().ToLowerInvariant(),
            manifest.IsSystem,
            enabled ? BuildIconUrl(record.PluginId, manifest) : null,
            publicPath);
    }

    /// <summary>
    /// 拼接插件图标地址
    /// </summary>
    /// <remarks>
    /// 图标路径相对插件前端资源根目录，前缀由宿主按挂载槽与 <c>basePath</c> 给出。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="manifest">插件清单</param>
    /// <returns>图标地址，未声明或路径越界时为空</returns>
    private string? BuildIconUrl(string pluginId, FurionPluginManifest manifest)
    {
        var icon = manifest.Frontend?.Icon;
        return string.IsNullOrWhiteSpace(icon) ? null : CombineIconUrl(administration.GetFrontendPrefix(pluginId), icon);
    }

    /// <summary>
    /// 拼接图标地址，拒绝绝对路径与上跳段
    /// </summary>
    /// <param name="frontendPrefix">插件前端前缀</param>
    /// <param name="icon">清单声明的图标相对路径</param>
    /// <returns>图标地址，未声明或路径越界时为空</returns>
    internal static string? CombineIconUrl(string frontendPrefix, string? icon)
    {
        if (string.IsNullOrWhiteSpace(icon)
            || icon.StartsWith('/')
            || icon.StartsWith('\\')
            || icon.Contains('\\')
            || icon.Split('/').Any(static segment => segment is ".." or "."))
        {
            return null;
        }

        var prefix = frontendPrefix.TrimEnd('/');
        return prefix + "/" + icon.TrimStart('/');
    }

    /// <summary>
    /// 把插件记录映射为详情
    /// </summary>
    /// <param name="record">插件记录</param>
    /// <param name="manifest">本地化后的清单</param>
    /// <param name="installed">是否来自安装账本</param>
    /// <returns>插件详情</returns>
    private FurionSandboxPluginDetail ToDetail(FurionPluginRecord record, FurionPluginManifest manifest, bool installed)
    {
        var pluginIdentity = new FurionSandboxPluginIdentity(
            record.PluginId,
            manifest.Name,
            manifest.Version,
            StateText(record),
            installed ? "installed" : "developer",
            record.Failure);
        var about = new FurionSandboxPluginAbout(
            manifest.Description,
            manifest.Author,
            manifest.Company,
            manifest.Contact?.Email,
            manifest.Contact?.Url,
            manifest.License,
            manifest.Repository,
            manifest.TargetFurionVersion,
            BuildIconUrl(record.PluginId, manifest),
            manifest.Homepage);
        var deployment = new FurionSandboxPluginDeployment(
            ShapeText(manifest.Shape),
            manifest.MountAt.ToString().ToLowerInvariant(),
            manifest.Entry,
            manifest.IsSystem,
            manifest.Frontend is not null,
            manifest.Process is not null,
            manifest.TargetFrameworks,
            manifest.SharedContracts);
        var dependencies = manifest.Dependencies
            .Select(static dependency => new FurionSandboxPluginDependency(dependency.Id, dependency.ConstraintDescription))
            .ToArray();
        var endpoints = manifest.Endpoints
            .Select(static endpoint => new FurionSandboxPluginEndpoint(endpoint.Method, endpoint.Path, endpoint.Permission, endpoint.Anonymous == true))
            .ToArray();
        var signature = manifest.Signature is null
            ? new FurionSandboxPluginSignature(false, null, null, null)
            : new FurionSandboxPluginSignature(true, manifest.Signature.Signer, manifest.Signature.Fingerprint, manifest.Signature.SignedAtUtc);
        var licensing = manifest.Licensing is null ? null : new FurionSandboxPluginLicensing(manifest.Licensing.Required);
        return new FurionSandboxPluginDetail(pluginIdentity, about, deployment, dependencies, manifest.NuGetPackages, endpoints, signature, licensing, ReadRootDocuments(record.InstallPath));
    }

}
