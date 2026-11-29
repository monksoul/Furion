// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Registry;

namespace Furion.Tests;

/// <summary>
/// 插件管理面按能力拆分的契约形状测试
/// </summary>
/// <remarks>
/// 生命周期管理面只组合只读查询面与生命周期操作面，自身不再声明成员。
/// 查询与操作各管一类能力，成员不得互相混入。
/// </remarks>
public sealed class FurionAdministrationSurfaceTests
{
    /// <summary>
    /// 只读查询面声明的成员
    /// </summary>
    private static readonly string[] s_queryMembers =
    [
        nameof(IFurionPluginQuery.AbandonedCleanups),
        nameof(IFurionPluginQuery.Find),
        nameof(IFurionPluginQuery.FindDependents),
        nameof(IFurionPluginQuery.GetFrontendPrefix),
        nameof(IFurionPluginQuery.GetPublicPrefix),
        nameof(IFurionPluginQuery.Installed),
        nameof(IFurionPluginQuery.IsActive),
        nameof(IFurionPluginQuery.IsInstalled),
        nameof(IFurionPluginQuery.PendingCleanup),
        nameof(IFurionPluginQuery.PendingRestarts),
        nameof(IFurionPluginQuery.Running)
    ];

    /// <summary>
    /// 生命周期操作面声明的成员
    /// </summary>
    private static readonly string[] s_operationMembers =
    [
        nameof(IFurionPluginLifecycleOperations.DisableAsync),
        nameof(IFurionPluginLifecycleOperations.EnableAsync),
        nameof(IFurionPluginLifecycleOperations.InitializeAsync),
        nameof(IFurionPluginLifecycleOperations.InstallAsync),
        nameof(IFurionPluginLifecycleOperations.ProvisionLicenseAsync),
        nameof(IFurionPluginLifecycleOperations.ReloadAsync),
        nameof(IFurionPluginLifecycleOperations.UninstallAsync),
        nameof(IFurionPluginLifecycleOperations.UpgradeAsync)
    ];

    /// <summary>
    /// 验证生命周期管理面只组合查询与操作两个能力面
    /// </summary>
    [Test]
    public async Task LifecycleAdministration_SplitByCapability()
    {
        var administration = typeof(IFurionPluginLifecycleAdministration);

        await Assert.That(administration.GetInterfaces().OrderBy(static type => type.FullName, StringComparer.Ordinal))
            .IsEquivalentTo([typeof(IFurionPluginLifecycleOperations), typeof(IFurionPluginQuery)], CollectionOrdering.Matching)
            .Because("the lifecycle administration contract must compose exactly the query and operations capabilities.");
        await Assert.That(administration.GetMembers()).IsEmpty()
            .Because("the composing contract must not redeclare members; they belong to the query and operations capabilities.");

        await Assert.That(DeclaredMemberNames(typeof(IFurionPluginQuery)))
            .IsEquivalentTo(s_queryMembers, CollectionOrdering.Matching)
            .Because("the query capability must own exactly the read members.");
        await Assert.That(typeof(IFurionPluginQuery).GetInterfaces()).IsEmpty()
            .Because("the query capability must not depend on another capability.");

        await Assert.That(DeclaredMemberNames(typeof(IFurionPluginLifecycleOperations)))
            .IsEquivalentTo(s_operationMembers, CollectionOrdering.Matching)
            .Because("the operations capability must own exactly the write members.");
        await Assert.That(typeof(IFurionPluginLifecycleOperations).GetInterfaces()).IsEmpty()
            .Because("the operations capability must not depend on another capability.");
    }

    /// <summary>
    /// 读出契约自己声明的成员名，属性只算一条，默认实现与访问器不算
    /// </summary>
    /// <param name="contract">契约类型</param>
    /// <returns>按序数排序的成员名</returns>
    private static string[] DeclaredMemberNames(Type contract)
    {
        string[] names =
        [
            .. contract.GetProperties().Select(static property => property.Name),
            .. contract.GetMethods().Where(static method => !method.IsSpecialName).Select(static method => method.Name)
        ];
        return [.. names.Order(StringComparer.Ordinal)];
    }
}
