// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Identity.Tests;

/// <summary>
/// 用户目录契约读写边界测试
/// </summary>
/// <remarks>
/// 共享只读契约不得携带写面。
/// 写面单独成契约并由清单声明为管理面契约。
/// </remarks>
public sealed class FurionUserDirectoryBoundaryTests
{
    /// <summary>
    /// 验证写面移出只读契约并声明为管理面契约
    /// </summary>
    [Test]
    public async Task UserDirectory_AssignAdmin_RequiresManagementSurface()
    {
        var readContract = typeof(IFurionUserDirectory);
        await Assert.That(readContract.GetMethod("AssignUserRolesAsync")).IsNull()
            .Because("the shared read-only contract must not expose the role assignment write surface");

        var writeContract = readContract.Assembly.GetType("Furion.Identity.IFurionUserDirectoryAdministration");
        await Assert.That(writeContract).IsNotNull()
            .Because("the write surface belongs to a dedicated administration contract");
        await Assert.That(writeContract!.GetMethod("AssignUserRolesAsync")).IsNotNull();
    }
}
