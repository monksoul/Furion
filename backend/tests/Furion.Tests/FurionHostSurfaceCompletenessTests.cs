// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 宿主装配服务清单与账目台账的完备性检查
/// </summary>
/// <remarks>
/// 枚举最小宿主装配完成的服务集合，每个服务类型都要落四态之一。
/// 未归属为 0 且没有过期账目才算通过。
/// 账目还要与生产边界清单和源码门禁关键词一致。
/// </remarks>
public sealed class FurionHostSurfaceCompletenessTests
{
    /// <summary>
    /// 宿主注册面每个服务类型都必须落四态之一
    /// </summary>
    [Test]
    public async Task HostRegistrationSurface_EveryServiceType_IsAttributed()
    {
        var (surface, registrationCount, root) = EnumerateHostSurface();
        try
        {
            await Assert.That(surface).Count().IsEqualTo(registrationCount);

            var counts = new Dictionary<FurionHostSurfaceDisposition, int>();
            var unassigned = new List<string>();
            var surfaceKeys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var type in surface)
            {
                var key = FurionHostSurfaceLedger.Describe(type);
                surfaceKeys.Add(key);
                if (!FurionHostSurfaceLedger.Entries.TryGetValue(key, out var entry))
                {
                    unassigned.Add($"{key} | assembly {type.Assembly.GetName().Name}");
                    continue;
                }

                counts[entry.Disposition] = counts.GetValueOrDefault(entry.Disposition) + 1;
            }

            var stale = FurionHostSurfaceLedger.Entries.Keys
                .Where(key => !surfaceKeys.Contains(key) && FurionHostSurfaceLedger.IsExpectedOnCurrentPlatform(key))
                .OrderBy(static key => key, StringComparer.Ordinal)
                .ToList();

            var summary = string.Join(", ", Enum.GetValues<FurionHostSurfaceDisposition>().Select(disposition => $"{disposition}={counts.GetValueOrDefault(disposition)}"));
            TestContext.Current!.Output.WriteLine($"Host registration surface: total={surface.Count}, {summary}, unassigned={unassigned.Count}, stale={stale.Count}.");
            foreach (var item in unassigned)
            {
                TestContext.Current!.Output.WriteLine("  unassigned " + item);
            }

            foreach (var item in stale)
            {
                TestContext.Current!.Output.WriteLine("  stale " + item);
            }

            await Assert.That(unassigned).IsEmpty();
            await Assert.That(stale).IsEmpty();
            await Assert.That(counts.Values.Sum()).IsEqualTo(surface.Count);
        }
        finally
        {
            root.Dispose();
        }
    }

    /// <summary>
    /// 账目与生产边界的硬拒绝清单、登记告警清单逐项一致
    /// </summary>
    [Test]
    public async Task HostSurfaceLedger_MatchesProductionBoundary()
    {
        var (surface, _, root) = EnumerateHostSurface();
        try
        {
            var mismatched = new List<string>();
            foreach (var type in surface)
            {
                if (!FurionHostSurfaceLedger.Entries.TryGetValue(FurionHostSurfaceLedger.Describe(type), out var entry))
                {
                    continue;
                }

                var runtimeRejected = entry.Disposition == FurionHostSurfaceDisposition.RejectedRuntime;
                if (FurionHostSurfaceBoundary.IsRejectedRuntime(type) != runtimeRejected)
                {
                    mismatched.Add($"{entry.ServiceTypeName} | runtime={runtimeRejected} | boundary={FurionHostSurfaceBoundary.IsRejectedRuntime(type)}");
                }

                if (FurionHostSurfaceBoundary.IsIgnoredServiceType(type) != entry.WarnsOnRegistration)
                {
                    mismatched.Add($"{entry.ServiceTypeName} | warns={entry.WarnsOnRegistration} | boundary={FurionHostSurfaceBoundary.IsIgnoredServiceType(type)}");
                }
            }

            await Assert.That(mismatched).IsEmpty().Because($"Host surface ledger disagrees with the production boundary: {string.Join("; ", mismatched)}");
        }
        finally
        {
            root.Dispose();
        }
    }

    /// <summary>
    /// 枚举最小宿主的装配完成服务集合
    /// </summary>
    /// <remarks>
    /// 走 AddFurion 的公开装配路径，配置与 TestHelpers.CreateApp 一致。
    /// </remarks>
    /// <returns>聚合服务类型清单、注册账条目数与内容根目录</returns>
    private static (IReadOnlyList<Type> Surface, int RegistrationCount, TempContentRoot Root) EnumerateHostSurface()
    {
        var root = new TempContentRoot(TestHelpers.CreateTempDirectory());
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { ContentRootPath = root.Path, EnvironmentName = "Production" });
        builder.AddFurion(options =>
        {
            options.Modules.LogOrderEnabled = false;
            options.PluginHost.PackageTrustPolicy = FurionPackageTrustPolicy.Warn;
        });
        var services = builder.Services;
        var registrations = FurionServiceLedger.Project(services, []);
        var surface = services
            .Select(static descriptor => descriptor.ServiceType)
            .DistinctBy(FurionHostSurfaceLedger.Describe)
            .OrderBy(FurionHostSurfaceLedger.Describe, StringComparer.Ordinal)
            .ToList();
        return (surface, registrations.Count, root);
    }

    /// <summary>
    /// 宿主装配测试的临时内容根目录
    /// </summary>
    /// <remarks>
    /// 包住一个可写临时目录作为宿主内容根，Dispose 删除整个目录。
    /// 测试枚举最小宿主装配的服务集合后用它清理。
    /// </remarks>
    /// <param name="Path">目录路径</param>
    private sealed record TempContentRoot(string Path) : IDisposable
    {
        /// <inheritdoc />
        public void Dispose() => TestHelpers.TryDeleteDirectory(Path);
    }
}
