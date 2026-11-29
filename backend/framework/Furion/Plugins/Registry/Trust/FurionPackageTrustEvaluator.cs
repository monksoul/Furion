// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Registry.Events;

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件包签名校验与作者信任判定
/// </summary>
/// <remarks>
/// 信任库、信任策略与通道信任各自独立判定。
/// </remarks>
internal sealed class FurionPackageTrustEvaluator
{
    /// <summary>
    /// 宿主选项
    /// </summary>
    private readonly FurionOptions _options;

    /// <summary>
    /// 宿主环境
    /// </summary>
    private readonly IHostEnvironment _environment;

    /// <summary>
    /// 作者受信库
    /// </summary>
    private readonly IFurionPackageTrustStore? _trustStore;

    /// <summary>
    /// 包签名算法
    /// </summary>
    private readonly IFurionPackageSignature _packageSignature;

    /// <summary>
    /// 事件总线
    /// </summary>
    private readonly IFurionEventBus _eventBus;

    /// <summary>
    /// 时钟
    /// </summary>
    private readonly TimeProvider _timeProvider;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger _logger;

    /// <summary>
    /// 初始化信任判定器
    /// </summary>
    /// <param name="options">宿主选项</param>
    /// <param name="environment">宿主环境</param>
    /// <param name="trustStore">作者受信库，空表示未装配</param>
    /// <param name="packageSignature">包签名算法</param>
    /// <param name="eventBus">事件总线</param>
    /// <param name="timeProvider">时钟</param>
    /// <param name="logger">日志记录器</param>
    /// <exception cref="ArgumentNullException">任一必填依赖为空时抛出</exception>
    public FurionPackageTrustEvaluator(
        FurionOptions options,
        IHostEnvironment environment,
        IFurionPackageTrustStore? trustStore,
        IFurionPackageSignature packageSignature,
        IFurionEventBus eventBus,
        TimeProvider timeProvider,
        ILogger logger)
    {
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(packageSignature);
        ArgumentNullException.ThrowIfNull(eventBus);
        ArgumentNullException.ThrowIfNull(timeProvider);
        ArgumentNullException.ThrowIfNull(logger);
        _options = options;
        _environment = environment;
        _trustStore = trustStore;
        _packageSignature = packageSignature;
        _eventBus = eventBus;
        _timeProvider = timeProvider;
        _logger = logger;
    }

    /// <summary>
    /// 校验包签名
    /// </summary>
    /// <param name="archive">包 zip</param>
    /// <param name="manifest">插件清单</param>
    /// <param name="signature">作者签名</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="FurionPluginPackageException">签名方案不受支持、包缺清单、内容或签名不符、入口缺失时抛出</exception>
    public async Task VerifySignatureAsync(ZipArchive archive, FurionPluginManifest manifest, FurionPluginSignature signature, CancellationToken cancellationToken)
    {
        if (signature.Version != IFurionPackageSignature.CurrentVersion)
        {
            throw FurionPluginPackageException.SignatureInvalid(manifest.Id, $"The signature uses scheme version {signature.Version}, which is no longer accepted. Re-sign the package with version {IFurionPackageSignature.CurrentVersion}.");
        }

        var manifestEntry = archive.Entries.FirstOrDefault(static entry => string.Equals(entry.FullName, FurionDefaults.ManifestFileName, StringComparison.OrdinalIgnoreCase))
            ?? throw FurionPluginPackageException.SignatureInvalid(manifest.Id, $"The package does not contain {FurionDefaults.ManifestFileName} at its root.");
        var manifestJson = await FurionPluginPackageReader.ReadEntryTextAsync(manifestEntry, FurionPluginPackageReader.MaxManifestEntryBytes, cancellationToken).ConfigureAwait(false);

        var canonical = _packageSignature.CreateCanonicalManifestJson(manifestJson, signature.Version);
        var packageFiles = archive.Entries
            .Where(static entry => !string.IsNullOrEmpty(entry.Name) && !string.Equals(entry.FullName, FurionDefaults.ManifestFileName, StringComparison.OrdinalIgnoreCase))
            .Select(entry => new KeyValuePair<string, Func<CancellationToken, Task<Stream>>>(entry.FullName,
                _ => Task.FromResult<Stream>(entry.Open())))
            .ToArray();
        var packageSha256 = await FurionPackageEntryDigest.ComputePackageAsync(packageFiles, cancellationToken).ConfigureAwait(false);
        if (!string.Equals(packageSha256, manifest.PackageSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw FurionPluginPackageException.SignatureInvalid(manifest.Id, "The package contents do not match the signed package digest.");
        }

        string? entrySha256 = null;
        if (!string.IsNullOrEmpty(manifest.Entry))
        {
            var physicalPaths = FurionPackageEntryPaths.Resolve(
                archive.Entries.Select(static entry => entry.FullName), manifest.Entry, manifest.TargetFrameworks);
            if (physicalPaths.Count == 0)
            {
                throw FurionPluginPackageException.SignatureInvalid(manifest.Id, $"Entry file '{manifest.Entry}' is not present in the package.");
            }

            var files = physicalPaths.Select(path =>
                new KeyValuePair<string, Func<CancellationToken, Task<Stream>>>(path,
                    token => Task.FromResult<Stream>(archive.Entries.First(entry => string.Equals(entry.FullName, path, StringComparison.Ordinal)).Open()))).ToArray();
            entrySha256 = await FurionPackageEntryDigest.ComputeAsync(files, cancellationToken);
        }

        if (!_packageSignature.Verify(signature, canonical, entrySha256))
        {
            throw FurionPluginPackageException.SignatureInvalid(manifest.Id, "The signature does not match the manifest and entry assembly.");
        }
    }

    /// <summary>
    /// 解析待重启升级副本在当前配置下的信任状态
    /// </summary>
    /// <remarks>
    /// 只返回状态，不按策略抛异常。
    /// </remarks>
    /// <param name="manifest">副本清单</param>
    /// <returns>信任状态</returns>
    /// <exception cref="ArgumentNullException">清单为空时抛出</exception>
    public FurionPackageTrustStatus EvaluateStagedUpgrade(FurionPluginManifest manifest) =>
        FurionStagedUpgradeTrust.Resolve(manifest, _options, _trustStore);

    /// <summary>
    /// 安装期作者信任决策
    /// </summary>
    /// <remarks>
    /// 签名密码学有效是信任判定的前提，调用方须先验签。
    /// 分发通道安装的包与管理员放行的未签名包一律放行，状态按实记未签名或不受信。
    /// 其余未签名或不受信作者在 Strict 下抛出，Warn 只记警告放行。
    /// </remarks>
    /// <param name="manifest">插件清单</param>
    /// <param name="channelTrusted">是否随宿主分发通道安装</param>
    /// <param name="allowUnsigned">已认证管理员是否对本次安装显式放行未签名包</param>
    /// <returns>本包作者信任状态</returns>
    /// <exception cref="FurionPluginOperationException">Strict 策略下无法建立信任时抛出</exception>
    public FurionPackageTrustStatus Evaluate(FurionPluginManifest manifest, bool channelTrusted, bool allowUnsigned)
    {
        var signature = manifest.Signature;
        if (channelTrusted)
        {
            if (signature is null)
            {
                _logger.LogInformation("Plugin {PluginId} arrives on the trusted bundled distribution channel and is unsigned; it is installed on channel trust.", manifest.Id);
                return FurionPackageTrustStatus.Unsigned;
            }

            if (_trustStore is not null && _trustStore.Contains(signature.Fingerprint))
            {
                return FurionPackageTrustStatus.Trusted;
            }

            _logger.LogInformation("Plugin {PluginId} arrives on the trusted bundled distribution channel; it is installed on channel trust even though its author {Signer} ({Fingerprint}) is not in the trusted store.", manifest.Id, signature.Signer, signature.Fingerprint);
            return FurionPackageTrustStatus.Untrusted;
        }

        if (signature is null && allowUnsigned)
        {
            _logger.LogInformation("Plugin {PluginId} is unsigned and an authenticated administrator explicitly allowed this install; it is installed on a one-time override and recorded as unsigned.", manifest.Id);
            return FurionPackageTrustStatus.Unsigned;
        }

        if (signature is null)
        {
            if (_options.PluginHost.PackageTrustPolicy != FurionPackageTrustPolicy.Warn)
            {
                throw FurionPluginOperationException.TrustUnsigned(manifest.Id);
            }

            _logger.LogWarning("Plugin {PluginId} is unsigned; the package trust policy is Warn, installation continues.", manifest.Id);
            return FurionPackageTrustStatus.Unsigned;
        }

        if (_trustStore is not null && _trustStore.Contains(signature.Fingerprint))
        {
            return FurionPackageTrustStatus.Trusted;
        }

        if (_options.PluginHost.PackageTrustPolicy != FurionPackageTrustPolicy.Warn)
        {
            throw FurionPluginOperationException.TrustUntrusted(manifest.Id, signature.Fingerprint, signature.Signer);
        }

        _logger.LogWarning("Plugin {PluginId} is signed by an untrusted author {Signer} ({Fingerprint}); the package trust policy is Warn, installation continues.", manifest.Id, signature.Signer, signature.Fingerprint);
        return FurionPackageTrustStatus.Untrusted;
    }

    /// <summary>
    /// 保留身份强制放行时记审计并发布事件
    /// </summary>
    /// <remarks>
    /// 只在安装选项允许覆盖保留身份时调用。
    /// </remarks>
    /// <param name="manifest">插件清单</param>
    /// <param name="reason">保留身份原因</param>
    /// <param name="channelTrusted">是否随宿主分发通道</param>
    /// <param name="authorTrusted">是否为配置受信作者</param>
    /// <param name="options">安装选项</param>
    /// <param name="cancellationToken">取消令牌</param>
    public async Task AuditReservedIdentityOverrideAsync(FurionPluginManifest manifest, string reason, bool channelTrusted, bool authorTrusted, FurionInstallOptions options, CancellationToken cancellationToken)
    {
        _logger.LogWarning("Plugin {PluginId} ({Version}) reserved identity {Reason} was force-installed by an authenticated administrator; channelTrusted={ChannelTrusted}, configAuthorTrusted={AuthorTrusted}, operator={Operator}.", manifest.Id, manifest.Version, reason, channelTrusted, authorTrusted, options.AuditOperator ?? "unknown");
        await _eventBus.PublishAsync(new FurionReservedIdentityOverriddenEvent(manifest.Id, manifest.Version, manifest.MountAt.ToString().ToLowerInvariant(), reason, options.AuditOperator, _timeProvider.GetUtcNow()), cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// Strict 下无受信作者时发出自锁告警
    /// </summary>
    /// <remarks>
    /// 新装包默认被拒，随宿主分发通道的包按通道信任安装。
    /// 只在非开发模式启动时告警，不阻断已装载插件。
    /// </remarks>
    public void EmitSelfLockWarningIfNeeded()
    {
        if (_options.PluginHost.PackageTrustPolicy != FurionPackageTrustPolicy.Strict
            || _environment.IsDevelopment()
            || (_trustStore is not null && _trustStore.Entries.Count > 0))
        {
            return;
        }

        _logger.LogWarning("Package trust policy is Strict but no trusted author is configured; new packages from the marketplace or upload will be rejected at install (bundled distribution packages still install). Code={TrustSelfLockCode}. Add the author fingerprint to Furion:PluginHost:TrustedAuthors, approve it from the management console, or set PackageTrustPolicy to Warn.", FurionDefaults.PluginTrustSelfLockCode);
    }

    /// <summary>
    /// 判断签名作者是否为配置静态受信
    /// </summary>
    /// <remarks>
    /// 签名密码学有效是前提，调用方须先验签。
    /// 只认配置来源的受信条目，运行时批准的条目不授予特权标识。
    /// 未装配受信库或清单无签名时返回假。
    /// </remarks>
    /// <param name="manifest">插件清单</param>
    /// <returns>是否为配置静态受信作者</returns>
    public bool IsConfigTrustedAuthor(FurionPluginManifest manifest)
    {
        if (manifest.Signature is not { } signature || _trustStore is null)
        {
            return false;
        }

        return _trustStore.Entries.Any(entry => entry.Source == FurionAuthorTrustEntry.ConfigSource
            && string.Equals(entry.Fingerprint, signature.Fingerprint, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// 判断特权挂载槽位来源是否受信
    /// </summary>
    /// <remarks>
    /// 通道受信与作者配置受信分开传入，任一为真即可占用特权槽位。
    /// 未装配或空的受信库都不构成作者信任。
    /// </remarks>
    /// <param name="channelTrusted">是否随宿主分发通道安装</param>
    /// <param name="authorTrusted">作者是否为配置静态受信</param>
    /// <returns>是否允许占用特权槽位</returns>
    public bool IsPrivilegedMountSlotTrusted(bool channelTrusted, bool authorTrusted)
        => channelTrusted || authorTrusted;
}
