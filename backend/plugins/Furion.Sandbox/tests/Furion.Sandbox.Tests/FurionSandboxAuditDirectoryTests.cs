// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Sandbox.Tests;

/// <summary>
/// 管理审计目录解析的测试
/// </summary>
/// <remarks>
/// 审计目录落在宿主数据目录，删除插件数据目录不影响审计目录。
/// 插件数据目录没有父目录时审计目录退回插件数据目录本身。
/// </remarks>
public sealed class FurionSandboxAuditDirectoryTests
{
    /// <summary>
    /// 验证审计目录落在插件数据目录之外
    /// </summary>
    [Test]
    public async Task ResolveAuditDirectory_StaysOutsidePluginDataDirectory()
    {
        var dataRoot = Path.Combine(Path.GetTempPath(), "furion-data");
        var pluginDataPath = Path.Combine(dataRoot, "furion-sandbox");

        var auditDirectory = FurionSandboxModule.ResolveAuditDirectory(pluginDataPath);

        await Assert.That(auditDirectory).IsEqualTo(Path.Combine(dataRoot, "management-audit"));
        await Assert.That(auditDirectory.StartsWith(pluginDataPath + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            .IsFalse()
            .Because("the audit directory must not sit inside the plugin data directory");
    }

    /// <summary>
    /// 验证插件数据目录为空或只含空白时抛出
    /// </summary>
    [Test]
    public async Task ResolveAuditDirectory_BlankPath_Throws()
    {
        await Assert.That(() => FurionSandboxModule.ResolveAuditDirectory(" ")).ThrowsExactly<ArgumentException>();
    }

    /// <summary>
    /// 验证插件数据目录为 null 时抛出
    /// </summary>
    [Test]
    public async Task ResolveAuditDirectory_NullPath_Throws()
    {
        await Assert.That(() => FurionSandboxModule.ResolveAuditDirectory(null!)).ThrowsExactly<ArgumentNullException>();
    }

    /// <summary>
    /// 验证插件数据目录没有父目录时退回插件数据目录本身
    /// </summary>
    [Test]
    public async Task ResolveAuditDirectory_WithoutParent_FallsBackToPluginDataDirectory()
    {
        var pluginDataPath = "furion-sandbox";

        var auditDirectory = FurionSandboxModule.ResolveAuditDirectory(pluginDataPath);

        await Assert.That(auditDirectory).IsEqualTo(Path.Combine(pluginDataPath, "management-audit"));
    }
}
