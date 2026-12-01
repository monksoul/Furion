// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;

namespace Furion.Tests;

/// <summary>
/// 共享契约程序集名称快照的测试
/// </summary>
/// <remarks>
/// 快照记录契约程序集名与提供这个程序集的插件目录。
/// 快照是进程内共享的静态数据，用例结束会撤销自己登记的名字。
/// 并发用例经反射读取内部视图字段，字段改名会让用例读取失败。
/// </remarks>
public sealed class FurionSharedContractsTests
{
    /// <summary>
    /// 验证空快照不含任意名称
    /// </summary>
    [Test]
    public async Task Contains_Empty_ReturnsFalse()
    {
        var contract = "Furion.Empty." + Guid.NewGuid().ToString("N") + ".Contracts";

        await Assert.That(FurionSharedContracts.Contains(contract)).IsFalse();
    }

    /// <summary>
    /// 验证重建快照按名命中并跨桶去重
    /// </summary>
    [Test]
    public async Task Refresh_ThenContains_ReflectsSnapshot()
    {
        FurionSharedContracts.Refresh("shared-a", ["Furion.X.Contracts", "Acme.Contracts"]);
        try
        {
            await Assert.That(FurionSharedContracts.Contains("Furion.X.Contracts")).IsTrue();
            await Assert.That(FurionSharedContracts.Contains("Acme.Contracts")).IsTrue();
            await Assert.That(FurionSharedContracts.Contains("Unknown.Contracts")).IsFalse();

            var rejection = (FurionPluginPackageException?)null;
            try
            {
                FurionSharedContracts.Refresh("shared-b", ["Furion.X.Contracts"]);
            }
            catch (FurionPluginPackageException exception)
            {
                rejection = exception;
            }

            await Assert.That(rejection).IsNotNull().Because("a shared contract name has a single owner");
            await Assert.That(rejection!.Code).IsEqualTo(FurionPluginPackageException.InvalidManifestCode);
        }
        finally
        {
            FurionSharedContracts.Remove("shared-a");
            FurionSharedContracts.Remove("shared-b");
        }
    }

    /// <summary>
    /// 验证按桶移除后不再命中
    /// </summary>
    [Test]
    public async Task Remove_Bucket_NoLongerContained()
    {
        var bucket = "shared-remove-" + Guid.NewGuid().ToString("N");
        var contract = "Furion.Remove." + Guid.NewGuid().ToString("N") + ".Contracts";
        FurionSharedContracts.Refresh(bucket, [contract]);
        FurionSharedContracts.Remove(bucket);

        await Assert.That(FurionSharedContracts.Contains(contract)).IsFalse();
    }

    /// <summary>
    /// 验证并发重建时读取方仍看到同源快照
    /// </summary>
    /// <remarks>
    /// 不允许出现名字已登记而目录仍指向旧提供方的混合视图。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task ConcurrentRebuild_ExposesSingleSourceContractView(CancellationToken cancellationToken)
    {
        var snapshotField = typeof(FurionSharedContracts).GetField("s_current", BindingFlags.Static | BindingFlags.NonPublic);
        await Assert.That(snapshotField).IsNotNull();
        var viewField = snapshotField!.FieldType.GetProperty("Directories")!;

        var consistent = 1;
        var prefix = "Furion.Concurrent." + Guid.NewGuid().ToString("N") + ".";
        var writers = Enumerable.Range(0, 8).Select(index => Task.Run(() =>
        {
            var pluginId = "shared-concurrent-" + prefix + index;
            var contract = prefix + index + ".Contracts";
            var directory = "/contracts/" + index;
            try
            {
                for (var round = 0; round < 200; round++)
                {
                    FurionSharedContracts.Refresh(pluginId, [contract], directory);
                    FurionSharedContracts.Remove(pluginId);
                }
            }
            finally
            {
                FurionSharedContracts.Remove(pluginId);
            }
        }, cancellationToken));
        var readers = Enumerable.Range(0, 4).Select(_ => Task.Run(() =>
        {
            for (var round = 0; round < 2000; round++)
            {
                var snapshot = snapshotField!.GetValue(null)!;
                var view = (IReadOnlyDictionary<string, string?>)viewField.GetValue(snapshot)!;
                foreach (var pair in view)
                {
                    if (pair.Key.StartsWith(prefix, StringComparison.Ordinal)
                        && (pair.Value is null || !pair.Value.StartsWith("/contracts/", StringComparison.Ordinal)))
                    {
                        Interlocked.Exchange(ref consistent, 0);
                    }
                }
            }
        }, cancellationToken));

        await Task.WhenAll(writers.Concat(readers)).WaitAsync(TimeSpan.FromSeconds(30), cancellationToken);

        await Assert.That(Volatile.Read(ref consistent)).IsEqualTo(1);
    }

    /// <summary>
    /// 验证清单声明的契约名含通配符时被拒绝
    /// </summary>
    /// <remarks>
    /// 契约名会拼进文件搜索模式，通配符会把定位变成模糊匹配，可能命中非预期程序集。
    /// </remarks>
    [Test]
    public async Task ContractName_WithWildcard_IsRejected()
    {
        var exception = (await Assert.That(() => FurionSharedContracts.Refresh("shared-wild", ["*"])).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("contracts");
        await Assert.That(FurionSharedContracts.Contains("*")).IsFalse();
    }

    /// <summary>
    /// 验证宿主与共享框架程序集名被拒绝登记
    /// </summary>
    /// <remarks>
    /// 这些名称由宿主或共享框架提供，插件自带的同名副本不能进默认上下文。
    /// </remarks>
    [Test]
    public async Task Refresh_RejectsFrameworkNames()
    {
        string[] names =
        [
            "System.Text.Json",
            "System.Private.CoreLib",
            "Microsoft.AspNetCore.Http",
            "Furion",
            "Furion.Abstractions",
            "Furion.Hosting",
            typeof(FurionSharedContractsTests).Assembly.GetName().Name!
        ];
        var entryAssemblyName = Assembly.GetEntryAssembly()?.GetName().Name;
        if (!string.IsNullOrWhiteSpace(entryAssemblyName) && !names.Contains(entryAssemblyName, StringComparer.Ordinal))
        {
            names = [.. names, entryAssemblyName];
        }

        foreach (var name in names)
        {
            var exception = (await Assert.That(() => FurionSharedContracts.Refresh("shared-reserved", [name])).ThrowsExactly<FurionPluginPackageException>())!;

            await Assert.That(exception.Code).IsEqualTo(FurionPluginPackageException.InvalidManifestCode);
            await Assert.That(FurionSharedContracts.Contains(name)).IsFalse();
        }
    }

    /// <summary>
    /// 验证合法插件契约程序集名可登记
    /// </summary>
    [Test]
    public async Task Refresh_LegitContractName_IsAccepted()
    {
        var suffix = "." + Guid.NewGuid().ToString("N");
        string[] contracts = ["Furion.Identity.Contracts" + suffix, "Furion.Tests.ProviderContract" + suffix];
        try
        {
            FurionSharedContracts.Refresh("shared-legit", contracts);

            foreach (var contract in contracts)
            {
                await Assert.That(FurionSharedContracts.Contains(contract)).IsTrue();
            }
        }
        finally
        {
            FurionSharedContracts.Remove("shared-legit");
        }
    }

    /// <summary>
    /// 验证宿主已提供的程序集名解析到宿主副本
    /// </summary>
    /// <remarks>
    /// 宿主信任的平台程序集由宿主自己装载，插件同名副本不得抢占默认上下文。
    /// </remarks>
    [Test]
    public async Task Preload_HostProvidedContract_DoesNotRequirePluginCopy()
    {
        var name = FindHostAssemblyName();
        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            FurionSharedContracts.Refresh("shared-host-copy", [name]);
            try
            {
                FurionSharedContracts.Preload("shared-host-copy", directory);

                var resolved = FurionSharedContracts.Resolve(name, directory);
                await Assert.That(resolved).IsNotNull()
                    .Because("a host-provided assembly name must resolve from the host, even when the plugin has no local copy");
            }
            finally
            {
                FurionSharedContracts.Remove("shared-host-copy");
            }
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }

    /// <summary>
    /// 查找信任平台中未被宿主提供的程序集名
    /// </summary>
    /// <returns>程序集简单名</returns>
    /// <exception cref="InvalidOperationException">找不到可用的平台程序集时抛出</exception>
    private static string FindHostAssemblyName()
    {
        var trustedPlatformAssemblies = ((string?)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES") ?? string.Empty)
            .Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries);
        foreach (var path in trustedPlatformAssemblies)
        {
            var name = Path.GetFileNameWithoutExtension(path);
            if (!string.IsNullOrEmpty(name)
                && !FurionHostAssemblyNames.IsHostProvided(name)
                && File.Exists(path))
            {
                return name;
            }
        }

        throw new InvalidOperationException("The test host did not expose a host-provided platform assembly.");
    }

    /// <summary>
    /// 验证空白插件标识与空契约清单抛参数异常
    /// </summary>
    [Test]
    public async Task Refresh_InvalidArguments_Throw()
    {
        var exception = (await Assert.That(() => FurionSharedContracts.Refresh(" ", [])).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception.ParamName).IsEqualTo("pluginId");
        var exception2 = (await Assert.That(() => FurionSharedContracts.Refresh("shared-d", null!)).ThrowsExactly<ArgumentNullException>())!;
        await Assert.That(exception2.ParamName).IsEqualTo("contracts");
        var exception3 = (await Assert.That(() => FurionSharedContracts.Remove(" ")).ThrowsExactly<ArgumentException>())!;
        await Assert.That(exception3.ParamName).IsEqualTo("pluginId");
    }
}
