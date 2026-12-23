// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Sandbox.Controllers;
using Furion.Web.Authentication;
using System.Reflection;

namespace Furion.Sandbox.Tests;

/// <summary>
/// 应用设置控制器权限声明测试
/// </summary>
public sealed class FurionSandboxAppSettingsControllerTests
{
    /// <summary>
    /// 验证读取走类级查看权限
    /// </summary>
    [Test]
    public async Task Read_UsesControllerViewPermission()
    {
        var controller = (await Assert.That(typeof(AppSettingsController).GetCustomAttribute<FurionPermissionAttribute>()).IsTypeOf<FurionPermissionAttribute>())!;
        await Assert.That(controller.Permission).IsEqualTo("plugins.view");

        var read = typeof(AppSettingsController).GetMethod(nameof(AppSettingsController.Read))!;
        await Assert.That(read.GetCustomAttributes(typeof(FurionPermissionAttribute), inherit: true)).IsEmpty();
    }

    /// <summary>
    /// 验证写入声明设置管理权限
    /// </summary>
    [Test]
    public async Task Write_DeclaresSettingsManagePermission()
    {
        var write = typeof(AppSettingsController).GetMethod(nameof(AppSettingsController.Write))!;
        var attribute = (await Assert.That((await Assert.That(write.GetCustomAttributes(typeof(FurionPermissionAttribute), inherit: true)).HasSingleItem())!).IsTypeOf<FurionPermissionAttribute>())!;

        await Assert.That(attribute.Permission).IsEqualTo("settings.manage");
    }
}
