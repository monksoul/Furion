// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Sandbox.Controllers;
using System.Text.Json;

namespace Furion.Tests;

/// <summary>
/// 运行时配置写入口的测试
/// </summary>
/// <remarks>
/// 安全相关的宿主配置节不允许从设置管理面改写。
/// </remarks>
public sealed class FurionSettingsControllerTests
{
    /// <summary>
    /// 验证写入宿主安全相关配置节被拒绝
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task Write_HostSecuritySection_IsRejected(CancellationToken cancellationToken)
    {
        var builder = new ConfigurationBuilder();
        builder.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Furion:PluginHost:RequirePackageIntegrity"] = "true"
        });
        builder.AddFurionConfiguration();
        var controller = new SettingsController(new FurionConfigurationAdministration(builder.Build()), new HttpContextAccessor());

        foreach (var key in new[] { "Furion:PluginHost:RequirePackageIntegrity", "Furion:Security:RequirePluginAuthorization" })
        {
            var exception = (await Assert.That(() => controller.Write(key, JsonSerializer.SerializeToElement(new { value = "false" }), cancellationToken)).ThrowsExactly<FurionConfigurationException>())!;
            await Assert.That(exception.Code).IsEqualTo(FurionConfigurationException.ProtectedKeyCode)
                .Because("security-critical host configuration must only change in configuration files and require a restart.");
        }
    }
}
