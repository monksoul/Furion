// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tool.Tests;

/// <summary>
/// furion new 输入校验测试
/// </summary>
/// <remarks>
/// 非法项目名与插件标识在解析阶段拒绝，不会传给 dotnet new。
/// </remarks>
public sealed partial class FurionToolCliCommandTests
{
    /// <summary>
    /// 验证含空格的项目名按用法错误拒绝
    /// </summary>
    [Test]
    public async Task New_InvalidProjectName_Rejected()
    {
        var (accepted, error) = InvokeNewParse(["Acme Plugin"]);

        await Assert.That(accepted).IsFalse()
            .Because("a project name with a space cannot become a valid C# namespace.");
        await Assert.That(error).Contains("project name");
    }

    /// <summary>
    /// 验证 C# 关键字不能作为项目名或命名空间段
    /// </summary>
    /// <param name="name">项目名</param>
    [Test]
    [Arguments("class")]
    [Arguments("Acme.class")]
    public async Task New_KeywordProjectName_Rejected(string name)
    {
        var (accepted, error) = InvokeNewParse([name]);

        await Assert.That(accepted).IsFalse()
            .Because("a C# keyword cannot become a namespace segment in the generated project.");
        await Assert.That(error).Contains("project name");
    }

    /// <summary>
    /// 验证大写插件标识按用法错误拒绝
    /// </summary>
    [Test]
    public async Task New_InvalidPluginId_Rejected()
    {
        var (accepted, error) = InvokeNewParse(["Acme.Plugin", "--plugin-id", "Acme.Plugin"]);

        await Assert.That(accepted).IsFalse()
            .Because("plugin ids are lowercase hyphen form; an invalid id must fail before dotnet new runs.");
        await Assert.That(error).Contains("plugin id");
    }

    /// <summary>
    /// 验证 Windows 保留设备名不能作为插件标识
    /// </summary>
    [Test]
    public async Task New_DeviceNamePluginId_Rejected()
    {
        var (accepted, error) = InvokeNewParse(["Acme.Plugin", "--plugin-id", "con"]);

        await Assert.That(accepted).IsFalse()
            .Because("windows reserved device names cannot become plugin directory names.");
        await Assert.That(error).Contains("plugin id");
    }

    /// <summary>
    /// 验证官方保留前缀 furion- 的插件标识被拒绝
    /// </summary>
    [Test]
    public async Task New_ReservedPluginPrefix_Rejected()
    {
        var (accepted, error) = InvokeNewParse(["Acme.Plugin", "--plugin-id", "furion-identity"]);

        await Assert.That(accepted).IsFalse()
            .Because("the furion- prefix is reserved for official plugins and must be rejected before scaffolding.");
        await Assert.That(error).Contains("plugin id");
    }

    /// <summary>
    /// 验证大脑数据目录保留名不能作为插件标识
    /// </summary>
    /// <param name="pluginId">保留目录名</param>
    [Test]
    [Arguments("management-audit")]
    [Arguments("dp-keys")]
    public async Task New_ReservedDataDirectoryPluginId_Rejected(string pluginId)
    {
        var (accepted, error) = InvokeNewParse(["Acme.Plugin", "--plugin-id", pluginId]);

        await Assert.That(accepted).IsFalse()
            .Because("reserved brain data directory names cannot become plugin ids.");
        await Assert.That(error).Contains("plugin id");
    }

    /// <summary>
    /// 验证大脑保留标识不能作为插件标识
    /// </summary>
    /// <param name="pluginId">保留标识</param>
    [Test]
    [Arguments("furion")]
    [Arguments("auth")]
    public async Task New_ReservedIdentityPluginId_Rejected(string pluginId)
    {
        var (accepted, error) = InvokeNewParse(["Acme.Plugin", "--plugin-id", pluginId]);

        await Assert.That(accepted).IsFalse()
            .Because("reserved brain identities cannot become plugin ids.");
        await Assert.That(error).Contains("plugin id");
    }

    /// <summary>
    /// 验证合法项目名与插件标识被接受
    /// </summary>
    [Test]
    public async Task New_ValidProjectNameAndPluginId_Accepted()
    {
        var (accepted, error) = InvokeNewParse(["Acme.Plugin", "--plugin-id", "acme-plugin"]);

        await Assert.That(accepted).IsTrue();
        await Assert.That(error).IsNull();
    }
}
