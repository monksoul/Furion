// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Identity;
using System.Runtime.CompilerServices;

namespace Furion.Tests;

/// <summary>
/// 契约程序集内部可见性边界的测试
/// </summary>
/// <remarks>
/// 契约包随 NuGet 发布，只向仓内实现与测试工程开放内部类型。
/// 第一方官方插件按第三方插件同一条公开契约使用，不读取契约内部类型。
/// </remarks>
public sealed class FurionContractIsolationTests
{
    /// <summary>
    /// 第一方官方插件程序集名
    /// </summary>
    private static readonly string[] s_firstPartyPlugins = ["Furion.Identity", "Furion.Sandbox"];

    /// <summary>
    /// 验证契约程序集不向第一方官方插件开放内部类型
    /// </summary>
    [Test]
    public async Task PublicContractAssemblies_DoNotFriendFirstPartyPlugins()
    {
        var friends = GetInternalsVisibleTo(typeof(FurionPluginCodeQualifier).Assembly);

        foreach (var plugin in s_firstPartyPlugins)
        {
            await Assert.That(friends.Contains(plugin)).IsFalse()
                .Because($"{plugin} must consume the public contract surface instead of contract internals");
        }
    }

    /// <summary>
    /// 读取程序集的内部可见友元程序集名
    /// </summary>
    /// <param name="assembly">目标程序集</param>
    /// <returns>友元程序集名集合</returns>
    private static HashSet<string> GetInternalsVisibleTo(Assembly assembly) =>
        assembly.GetCustomAttributes<InternalsVisibleToAttribute>()
            .Select(attribute => attribute.AssemblyName.Split(',')[0].Trim())
            .ToHashSet(StringComparer.Ordinal);
}
