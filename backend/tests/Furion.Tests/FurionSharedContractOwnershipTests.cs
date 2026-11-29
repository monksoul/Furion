// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;

namespace Furion.Tests;

/// <summary>
/// 共享契约名归属测试
/// </summary>
/// <remarks>
/// 共享契约名归首个声明的插件所有，其他插件再声明同名契约按清单冲突拒绝。
/// 提供者卸载后契约名释放，其他插件可以登记。
/// 同一插件重复声明自己已有的契约名照常放行。
/// </remarks>
public sealed class FurionSharedContractOwnershipTests
{
    /// <summary>
    /// 第二个提供者声明同名契约被拒绝，原提供者归属不变
    /// </summary>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task SecondProviderDeclaringSameContract_IsRejected()
    {
        var contract = "Acme.Ownership" + Guid.NewGuid().ToString("N") + ".Contracts";
        var owner = "owner-" + Guid.NewGuid().ToString("N");
        var intruder = "intruder-" + Guid.NewGuid().ToString("N");
        try
        {
            FurionSharedContracts.Refresh(owner, [contract]);
            await Assert.That(FurionSharedContracts.Contains(contract)).IsTrue();

            FurionPluginPackageException? rejection = null;
            try
            {
                FurionSharedContracts.Refresh(intruder, [contract]);
            }
            catch (FurionPluginPackageException exception)
            {
                rejection = exception;
            }

            await Assert.That(rejection).IsNotNull().Because("a shared contract name has a single owner");
            await Assert.That(rejection!.Code).IsEqualTo(FurionPluginPackageException.InvalidManifestCode);
            await Assert.That(FurionSharedContracts.Contains(contract)).IsTrue().Because("the original provider keeps the contract name");
        }
        finally
        {
            FurionSharedContracts.Remove(owner);
            FurionSharedContracts.Remove(intruder);
        }
    }

    /// <summary>
    /// 提供者释放契约名后其他插件可以登记
    /// </summary>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task OwnerReleasedContract_AllowsAnotherProvider()
    {
        var contract = "Acme.Release" + Guid.NewGuid().ToString("N") + ".Contracts";
        var owner = "owner-" + Guid.NewGuid().ToString("N");
        var successor = "successor-" + Guid.NewGuid().ToString("N");
        try
        {
            FurionSharedContracts.Refresh(owner, [contract]);
            FurionSharedContracts.Remove(owner);
            await Assert.That(FurionSharedContracts.Contains(contract)).IsFalse();

            FurionSharedContracts.Refresh(successor, [contract]);
            await Assert.That(FurionSharedContracts.Contains(contract)).IsTrue().Because("the contract name is free after the owner releases it");
        }
        finally
        {
            FurionSharedContracts.Remove(owner);
            FurionSharedContracts.Remove(successor);
        }
    }

    /// <summary>
    /// 同一插件重复声明自己已有的契约名照常放行
    /// </summary>
    /// <returns>完成断言的任务</returns>
    [Test]
    public async Task SameOwnerRefreshingSameContract_IsAccepted()
    {
        var first = "Acme.Keep" + Guid.NewGuid().ToString("N") + ".Contracts";
        var second = "Acme.Keep" + Guid.NewGuid().ToString("N") + ".Abstractions";
        var owner = "owner-" + Guid.NewGuid().ToString("N");
        try
        {
            FurionSharedContracts.Refresh(owner, [first]);
            FurionSharedContracts.Refresh(owner, [first, second]);
            await Assert.That(FurionSharedContracts.Contains(first)).IsTrue();
            await Assert.That(FurionSharedContracts.Contains(second)).IsTrue();
        }
        finally
        {
            FurionSharedContracts.Remove(owner);
        }
    }
}
