// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;

namespace Furion.Tests;

/// <summary>
/// 共享契约重复解析缓存的测试
/// </summary>
/// <remarks>
/// 同一契约重复解析命中已装载程序集，直接返回缓存实例。
/// </remarks>
[ParallelLimiter<FurionHostParallelLimit>]
public sealed class FurionSharedContractsCacheTests
{
    /// <summary>
    /// 同一契约重复解析返回同一个已装载程序集实例
    /// </summary>
    [Test]
    public async Task Resolve_Repeated_ReturnsSameCachedAssembly()
    {
        var source = Path.Combine(AppContext.BaseDirectory, "Furion.TestPlugin.Dependency.dll");
        if (!File.Exists(source))
        {
            return;
        }

        var directory = TestHelpers.CreateTempDirectory();
        try
        {
            File.Copy(source, Path.Combine(directory, "Furion.TestPlugin.Dependency.dll"));
            FurionSharedContracts.Refresh("cache-probe", ["Furion.TestPlugin.Dependency"], directory);
            try
            {
                var first = FurionSharedContracts.Resolve("Furion.TestPlugin.Dependency", directory);
                var second = FurionSharedContracts.Resolve("Furion.TestPlugin.Dependency", directory);

                await Assert.That(first).IsNotNull();
                await Assert.That(second).IsSameReferenceAs(first);
            }
            finally
            {
                FurionSharedContracts.Remove("cache-probe");
            }
        }
        finally
        {
            TestHelpers.TryDeleteDirectory(directory);
        }
    }
}
