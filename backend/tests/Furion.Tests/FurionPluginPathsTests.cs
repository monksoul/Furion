// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Storage;

namespace Furion.Tests;

/// <summary>
/// 插件路径安全校验测试
/// </summary>
/// <remarks>
/// 归档条目名规则必须是跨平台固定集，不随运行平台的非法字符集变化。
/// </remarks>
public sealed class FurionPluginPathsTests
{
    /// <summary>
    /// 验证跨平台不可解压的条目名一律拒绝
    /// </summary>
    /// <param name="entryName">归档条目名</param>
    [Test]
    [Arguments("bad|name.dll")]
    [Arguments("bad:name.dll")]
    [Arguments("bad*name.dll")]
    [Arguments("bad?name.dll")]
    [Arguments("bad\"name.dll")]
    [Arguments("bad<name>.dll")]
    [Arguments("nested\\bad:name.dll")]
    [Arguments("trailing./x.dll")]
    [Arguments("trailing /x.dll")]
    [Arguments("empty//segment.dll")]
    [Arguments("../escape.dll")]
    [Arguments("CON.dll")]
    [Arguments("nested/nul.txt")]
    [Arguments("bad\u0001name.dll")]
    public async Task IsSafeEntryName_UnportableNames_Rejected(string entryName) =>
        await Assert.That(FurionPluginPaths.IsSafeEntryName(entryName)).IsFalse();

    /// <summary>
    /// 验证常规条目名与嵌套布局放行
    /// </summary>
    /// <param name="entryName">归档条目名</param>
    [Test]
    [Arguments("Furion.Plugin1.dll")]
    [Arguments("lib/net11.0/Furion.Plugin1.dll")]
    [Arguments("runtimes/win-x64/native/demo.dll")]
    [Arguments("wwwroot/assets/index.css")]
    [Arguments("console.dll")]
    public async Task IsSafeEntryName_PortableNames_Accepted(string entryName) =>
        await Assert.That(FurionPluginPaths.IsSafeEntryName(entryName)).IsTrue();
}
