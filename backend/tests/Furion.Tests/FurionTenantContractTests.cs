// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 租户契约形状与标识语义测试
/// </summary>
/// <remarks>
/// 租户契约是对外隔离边界，成员集合只增不改，标识相等性只看标识本身。
/// </remarks>
public sealed class FurionTenantContractTests
{
    /// <summary>
    /// 验证租户契约成员集合最小且固定
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task MemberCount_IsMinimal(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var interfaceMembers = typeof(IFurionTenant)
            .GetMembers(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Select(static member => member.Name)
            .Where(static name => !name.StartsWith("get_", StringComparison.Ordinal)
                && !name.StartsWith("set_", StringComparison.Ordinal)
                && !name.StartsWith("add_", StringComparison.Ordinal)
                && !name.StartsWith("remove_", StringComparison.Ordinal))
            .OrderBy(static name => name, StringComparer.Ordinal)
            .ToArray();
        await Assert.That(interfaceMembers).IsEquivalentTo(
        [
            "Current", "KeyPrefix", "QualifyKey", "QualifyPath", "TenantId"
        ]);

        var identityProperties = typeof(FurionTenantIdentity)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(static property => property.Name)
            .OrderBy(static name => name, StringComparer.Ordinal)
            .ToArray();
        await Assert.That(identityProperties).IsEquivalentTo(["Name", "TenantId"]);

        foreach (var property in typeof(FurionTenantIdentity).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            await Assert.That(property.GetSetMethod(nonPublic: false)).IsNull()
                .Because($"FurionTenantIdentity.{property.Name} must stay read-only.");
        }
    }

    /// <summary>
    /// 验证标识相等性只看标识不看展示名
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Identity_EqualsIgnoresDisplayName(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var left = new FurionTenantIdentity("acme", "Acme One");
        var right = new FurionTenantIdentity("acme", "Acme Two");

        await Assert.That(left).IsEqualTo(right);
        await Assert.That(left.GetHashCode()).IsEqualTo(right.GetHashCode());
        await Assert.That(left).IsNotEqualTo(new FurionTenantIdentity("other", "Acme One"));
    }

    /// <summary>
    /// 验证非法标识在构造期被拒绝
    /// </summary>
    /// <param name="tenantId">非法标识</param>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Arguments("Acme")]
    [Arguments(".acme")]
    [Arguments("acme.")]
    [Arguments("acme..ops")]
    [Arguments("acme/ops")]
    public async Task InvalidIdentity_IsRejected(string tenantId, CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        await Assert.That(() => new FurionTenantIdentity(tenantId)).ThrowsExactly<FurionTenantException>();
    }

    /// <summary>
    /// 验证标识长度边界为 1 至 128
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task IdentityLengthBoundary_IsEnforced(CancellationToken cancellationToken)
    {
        _ = cancellationToken;
        var max = new FurionTenantIdentity(new string('a', 128));
        await Assert.That(max.TenantId.Length).IsEqualTo(128);
        await Assert.That(() => new FurionTenantIdentity(new string('a', 129))).ThrowsExactly<FurionTenantException>();
        await Assert.That(() => new FurionTenantIdentity(" ")).ThrowsExactly<ArgumentException>();
    }
}
