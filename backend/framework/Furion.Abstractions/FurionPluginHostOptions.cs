// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion;

/// <summary>
/// 插件宿主分组选项
/// </summary>
/// <remarks>
/// 含目录、包信任、开发来源、生命周期与健康检查。
/// 配置节 Furion:PluginHost。
/// </remarks>
public sealed class FurionPluginHostOptions
{
    /// <summary>
    /// 受信作者指纹清单，赋值时复制一份
    /// </summary>
    private IReadOnlyList<string> _trustedAuthors = [];

    /// <summary>
    /// 开发来源目录清单，赋值时复制一份
    /// </summary>
    private IReadOnlyList<string> _developerPaths = [];

    /// <summary>
    /// 插件安装根目录
    /// </summary>
    /// <remarks>
    /// 默认 <c>furion-plugins</c>。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public string InstallDirectory
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = "furion-plugins";

    /// <summary>
    /// 大脑数据目录
    /// </summary>
    /// <remarks>
    /// 默认 <c>furion-data</c>。
    /// 存放大脑自己的数据，例如插件记录目录 <c>records</c> 与待清理记录 <c>pending.json</c>。
    /// 插件数据按插件标识分目录。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public string DataDirectory
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = "furion-data";

    /// <summary>
    /// 插件包大小上限，默认 100 MiB
    /// </summary>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public long MaxPackageSizeBytes
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = FurionDefaults.DefaultMaxPackageSizeBytes;

    /// <summary>
    /// 随宿主一起分发的插件包目录
    /// </summary>
    /// <remarks>
    /// 默认探测宿主基目录下的 <c>furion-bundled</c> 目录，存在就在启动时安装其中全部包。
    /// 显式置空可以关闭。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public string? BundledDirectory
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = Path.Combine(AppContext.BaseDirectory, "furion-bundled");

    /// <summary>
    /// 是否强制校验插件包完整性，默认真
    /// </summary>
    /// <remarks>
    /// 为真时入口程序集或清单被篡改、完整性哈希表缺失或损坏都拒绝激活。
    /// 为假时只记日志并继续激活。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public bool RequirePackageIntegrity
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = true;

    /// <summary>
    /// 插件包作者信任策略，默认 <see cref="FurionPackageTrustPolicy.Strict" />
    /// </summary>
    /// <remarks>
    /// 严格策略拒绝未签名或作者不受信的包。
    /// 设为 <see cref="FurionPackageTrustPolicy.Warn" /> 只记警告并放行，供开发联调。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public FurionPackageTrustPolicy PackageTrustPolicy
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = FurionPackageTrustPolicy.Strict;

    /// <summary>
    /// 静态配置的受信作者公钥指纹列表，默认空
    /// </summary>
    /// <remarks>
    /// 每项是作者公钥 SPKI DER 的 SHA-256 大写十六进制摘要。
    /// 启动时合并进受信库，运行期间管理面删不掉。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项已冻结后赋值时抛出</exception>
    public IReadOnlyList<string> TrustedAuthors
    {
        get => _trustedAuthors;
        set
        {
            ThrowIfFrozen();
            _trustedAuthors = value is null ? [] : [.. value.Select(static fingerprint => fingerprint.ToUpperInvariant())];
        }
    }

    /// <summary>
    /// 官方市场许可公钥，默认空
    /// </summary>
    /// <remarks>
    /// 付费插件许可验签的信任根，PEM 格式。
    /// 不配置时付费插件一律拒绝激活。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public string? LicensePublicKey
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    }

    /// <summary>
    /// 开发模式插件输出目录清单，默认空
    /// </summary>
    /// <remarks>
    /// 每项指向含 <c>furion-plugin.json</c> 与插件程序集的项目输出目录。
    /// 启动时当作已安装处理，不复制文件。
    /// 目录里带 PDB 时断点直接命中。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项已冻结后赋值时抛出</exception>
    public IReadOnlyList<string> DeveloperPaths
    {
        get => _developerPaths;
        set
        {
            ThrowIfFrozen();
            _developerPaths = value is null ? [] : [.. value];
        }
    }

    /// <summary>
    /// 用宿主解析出的开发目录替换当前清单
    /// </summary>
    /// <remarks>
    /// 仅供大脑在冻结后写入启动期解析结果，插件不能调用。
    /// </remarks>
    /// <param name="directories">解析出的开发插件输出目录</param>
    internal void ReplaceDeveloperPaths(IReadOnlyList<string> directories)
        => _developerPaths = directories is null ? [] : [.. directories];

    /// <summary>
    /// 开发模式插件约定根目录，默认空
    /// </summary>
    /// <remarks>
    /// 指向插件项目根目录，通常就是仓库的 <c>plugins</c> 目录。
    /// 目录下每个插件项目按 {插件项目}/bin/{构建配置}/net*/ 组织编译输出。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public string? DeveloperDirectory
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    }

    /// <summary>
    /// 是否启用开发模式插件自动探测，默认真
    /// </summary>
    /// <remarks>
    /// 为真时只在开发环境或调试器附加时从宿主基目录向上查找 <c>plugins</c> 目录。
    /// 生产环境不隐式扫描。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public bool DeveloperScanEnabled
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = true;

    /// <summary>
    /// 开发模式自动探测的约定根起点目录，默认空
    /// </summary>
    /// <remarks>
    /// 仅测试运行器与宿主级重定位使用，为空时从 <see cref="AppContext.BaseDirectory"/> 向上探测。
    /// 不是公开配置面，设置它不改变自动探测的约定目录名、向上层数上限与来源优先级。
    /// </remarks>
    internal string? DeveloperConventionBaseDirectory { get; set; }

    /// <summary>
    /// 插件启动限时，默认 30 秒
    /// </summary>
    /// <remarks>
    /// 插件 <c>StartAsync</c> 超过限时就取消并放弃，宿主启动照常继续。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public TimeSpan StartupTimeout
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = FurionDefaults.PluginStartupTimeout;

    /// <summary>
    /// 插件停止限时，默认 15 秒
    /// </summary>
    /// <remarks>
    /// 插件 <c>StopAsync</c> 与 <c>DisposeAsync</c> 超过限时就取消并放弃，卸载照常继续。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public TimeSpan ShutdownTimeout
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = FurionDefaults.PluginShutdownTimeout;

    /// <summary>
    /// 请求级插件作用域释放限时，默认 2 秒
    /// </summary>
    /// <remarks>
    /// 单个请求收尾时释放插件作用域的限时，与停止限时分开。
    /// 超过限时就放弃本次释放并记日志，响应照常结束。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public TimeSpan RequestDisposeTimeout
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = FurionDefaults.PluginRequestDisposeTimeout;

    /// <summary>
    /// 待清理残留清扫间隔，默认 30 秒
    /// </summary>
    /// <remarks>
    /// 卸载后残留文件与登记项由后台按这个周期清扫。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public TimeSpan PendingCleanupSweepInterval
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 待清理残留最大重试次数，默认 10
    /// </summary>
    /// <remarks>
    /// 连续删除残留失败达到这个次数就停止重试，等待人工处理。
    /// 重装同名插件会撤销对应的残留条目。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public int MaxCleanupAttempts
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = 10;

    /// <summary>
    /// 卸载回收轮询间隔，默认 200 毫秒
    /// </summary>
    /// <remarks>
    /// 卸载后按这个间隔检查程序集是否回收。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public TimeSpan UnloadPollInterval
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = TimeSpan.FromMilliseconds(200);

    /// <summary>
    /// 卸载期缓存锚点等待预算覆盖值，默认空
    /// </summary>
    /// <remarks>
    /// 为空时取停止限时与 30 秒的较大者。
    /// 供测试与诊断缩短预算，生产不使用。
    /// </remarks>
    internal TimeSpan? CacheEvictionBudget { get; set; }

    /// <summary>
    /// 卸载回收确认上限时长，默认 10 秒
    /// </summary>
    /// <remarks>
    /// 卸载后等待程序集回收并删除安装目录的最长时长。
    /// 超过时转入待清理清单，由周期清扫处理。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public TimeSpan UnloadTimeout
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = TimeSpan.FromSeconds(10);

    /// <summary>
    /// 单个插件健康检查项超时，默认 5 秒
    /// </summary>
    /// <remarks>
    /// 单个检查项超时记为不健康，不阻塞其余检查。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public TimeSpan HealthCheckTimeout
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = TimeSpan.FromSeconds(5);

    /// <summary>
    /// 插件健康主动巡检周期，默认 30 秒
    /// </summary>
    /// <remarks>
    /// 按这个周期评估运行中插件的健康，状态翻转时发事件。
    /// 设为无限时间跨度可以关闭主动巡检。
    /// </remarks>
    /// <exception cref="NotSupportedException">选项在冻结后修改时抛出</exception>
    public TimeSpan HealthCheckPeriod
    {
        get;
        set
        {
            ThrowIfFrozen();
            field = value;
        }
    } = TimeSpan.FromSeconds(30);

    /// <summary>
    /// 是否已冻结
    /// </summary>
    private bool _frozen;

    /// <summary>
    /// 已冻结时拒绝修改
    /// </summary>
    /// <exception cref="NotSupportedException">校验后再次修改时抛出</exception>
    private void ThrowIfFrozen()
    {
        if (_frozen)
        {
            throw new NotSupportedException("Plugin host options are frozen after validation; change them only during host configuration.");
        }
    }

    /// <summary>
    /// 校验分组配置
    /// </summary>
    /// <exception cref="ArgumentException">目录空白或受信作者指纹不是 64 个十六进制字符时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">包大小、限时、重试次数或巡检周期非法，信任策略未定义时抛出</exception>
    internal void Validate()
    {
        if (string.IsNullOrWhiteSpace(InstallDirectory))
        {
            throw new ArgumentException($"{nameof(InstallDirectory)} must not be empty.", nameof(InstallDirectory));
        }

        if (string.IsNullOrWhiteSpace(DataDirectory))
        {
            throw new ArgumentException($"{nameof(DataDirectory)} must not be empty.", nameof(DataDirectory));
        }

        if (BundledDirectory is not null && string.IsNullOrWhiteSpace(BundledDirectory))
        {
            throw new ArgumentException($"{nameof(BundledDirectory)} must not be empty when set.", nameof(BundledDirectory));
        }

        if (DeveloperDirectory is not null && string.IsNullOrWhiteSpace(DeveloperDirectory))
        {
            throw new ArgumentException($"{nameof(DeveloperDirectory)} must not be empty when set.", nameof(DeveloperDirectory));
        }

        if (MaxPackageSizeBytes <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxPackageSizeBytes), "MaxPackageSizeBytes must be positive.");
        }

        if (StartupTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(StartupTimeout), "StartupTimeout must be positive.");
        }

        if (ShutdownTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(ShutdownTimeout), "ShutdownTimeout must be positive.");
        }

        if (RequestDisposeTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(RequestDisposeTimeout), "RequestDisposeTimeout must be positive.");
        }

        if (PendingCleanupSweepInterval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(PendingCleanupSweepInterval), "PendingCleanupSweepInterval must be positive.");
        }

        if (MaxCleanupAttempts <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(MaxCleanupAttempts), "MaxCleanupAttempts must be positive.");
        }

        if (UnloadPollInterval <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(UnloadPollInterval), "UnloadPollInterval must be positive.");
        }

        if (UnloadTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(UnloadTimeout), "UnloadTimeout must be positive.");
        }

        if (HealthCheckTimeout <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(HealthCheckTimeout), "HealthCheckTimeout must be positive.");
        }

        if (HealthCheckPeriod != Timeout.InfiniteTimeSpan && HealthCheckPeriod <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(HealthCheckPeriod), "HealthCheckPeriod must be positive or infinite.");
        }

        if (PackageTrustPolicy is not (FurionPackageTrustPolicy.Strict or FurionPackageTrustPolicy.Warn))
        {
            throw new ArgumentOutOfRangeException(nameof(PackageTrustPolicy), "PackageTrustPolicy must be either Strict or Warn; any other value is rejected so a bad configuration cannot relax package trust.");
        }

        ArgumentNullException.ThrowIfNull(TrustedAuthors);
        foreach (var fingerprint in TrustedAuthors)
        {
            if (fingerprint is null
                || fingerprint.Length != 64
                || !fingerprint.All(Uri.IsHexDigit))
            {
                throw new ArgumentException("TrustedAuthors must contain 64-character hexadecimal SHA-256 fingerprints.", nameof(TrustedAuthors));
            }
        }

        _frozen = true;
    }

    /// <summary>
    /// 创建独立快照
    /// </summary>
    /// <returns>列表已复制的快照</returns>
    internal FurionPluginHostOptions Snapshot()
    {
        var clone = (FurionPluginHostOptions)MemberwiseClone();
        clone._trustedAuthors = TrustedAuthors is null ? [] : [.. TrustedAuthors];
        clone._developerPaths = DeveloperPaths is null ? [] : [.. DeveloperPaths];
        return clone;
    }
}
