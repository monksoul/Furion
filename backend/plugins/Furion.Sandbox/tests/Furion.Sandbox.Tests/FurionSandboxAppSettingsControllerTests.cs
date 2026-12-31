// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Sandbox.Controllers;
using Furion.Sandbox.Models;
using Furion.Sandbox.Settings;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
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

    /// <summary>
    /// 验证集合超限返回 400 并指向对应字段
    /// </summary>
    [Test]
    public async Task Write_OversizedCollections_Returns400WithMatchingField()
    {
        var directory = Path.Combine(Path.GetTempPath(), "furion-app-settings-controller-" + Guid.NewGuid().ToString("N"));
        try
        {
            var controller = new AppSettingsController(new FurionSandboxAppSettingsStore(directory), new HttpContextAccessor());
            var pinned = Enumerable.Range(0, FurionSandboxAppSettingsStore.MaxPinned + 1).Select(static index => "pin-" + index).ToArray();
            var ungrouped = Enumerable.Range(0, FurionSandboxAppSettingsStore.MaxPluginsPerGroup + 1).Select(static index => "plugin-" + index).ToArray();
            var aliases = Enumerable.Range(0, FurionSandboxAppSettingsStore.MaxPluginsPerGroup + 1)
                .ToDictionary(static index => "plugin-" + index, static index => "Alias", StringComparer.Ordinal);

            await AssertBadRequestField(controller, new FurionSandboxAppSettingsWriteRequest(pinned, [], [], null), nameof(FurionSandboxAppSettings.PinnedPluginIds));
            await AssertBadRequestField(controller, new FurionSandboxAppSettingsWriteRequest([], [], ungrouped, null), nameof(FurionSandboxAppSettings.UngroupedPluginIds));
            await AssertBadRequestField(controller, new FurionSandboxAppSettingsWriteRequest([], [], [], aliases), nameof(FurionSandboxAppSettings.Aliases));
        }
        finally
        {
            try
            {
                Directory.Delete(directory, recursive: true);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _ = exception;
            }
        }
    }

    /// <summary>
    /// 断言写入返回 400 且错误字段匹配
    /// </summary>
    /// <param name="controller">应用设置控制器</param>
    /// <param name="request">写入请求</param>
    /// <param name="field">期望的错误字段名</param>
    private static async Task AssertBadRequestField(AppSettingsController controller, FurionSandboxAppSettingsWriteRequest request, string field)
    {
        var result = controller.Write(request);
        var badRequest = (await Assert.That(result).IsTypeOf<BadRequestObjectResult>())!;
        await Assert.That(badRequest.StatusCode).IsEqualTo(StatusCodes.Status400BadRequest);
        var details = (await Assert.That(badRequest.Value).IsTypeOf<ValidationProblemDetails>())!;
        await Assert.That(details.Errors.ContainsKey(field)).IsTrue();
    }
}
