// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Storage;

namespace Furion.Tests;

/// <summary>
/// 插件路径安全校验的边界测试
/// </summary>
/// <remarks>
/// 覆盖相对路径、命令相对路径与归档条目名三套边界的放行侧与拒绝侧。
/// 拒绝侧含空值、根路径、盘符段、父级穿越、空段、保留设备名与不可打印字符。
/// </remarks>
public sealed class FurionPluginPathSafetyTests
{
    /// <summary>
    /// 验证相对路径拒绝空值与不安全形态
    /// </summary>
    /// <param name="path">待校验路径</param>
    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("/absolute.dll")]
    [Arguments(@"\\server\share\x.dll")]
    [Arguments("..")]
    [Arguments("../escape.dll")]
    [Arguments("nested/../escape.dll")]
    [Arguments(".")]
    [Arguments("./x.dll")]
    [Arguments("C:\\drive.dll")]
    [Arguments("nested/bad:name.dll")]
    [Arguments("CON")]
    [Arguments("nested/NUL.txt")]
    [Arguments("trailing.")]
    [Arguments("trailing ")]
    [Arguments("bad?.txt")]
    [Arguments("empty//segment.dll")]
    [Arguments(@"empty\\segment.dll")]
    public async Task IsSafeRelativePath_UnsafeForms_Rejected(string? path)
        => await Assert.That(FurionPluginPaths.IsSafeRelativePath(path!)).IsFalse();

    /// <summary>
    /// 验证相对路径放行常规包内路径
    /// </summary>
    /// <param name="path">待校验路径</param>
    [Test]
    [Arguments("Furion.Plugin1.dll")]
    [Arguments("lib/net11.0/Furion.Plugin1.dll")]
    [Arguments("lib\\net11.0\\Furion.Plugin1.dll")]
    [Arguments("wwwroot/assets/site.css")]
    [Arguments("wwwroot/")]
    public async Task IsSafeRelativePath_PackagePaths_Accepted(string path)
        => await Assert.That(FurionPluginPaths.IsSafeRelativePath(path)).IsTrue();

    /// <summary>
    /// 验证静态资源路径把空路径按目录请求放行
    /// </summary>
    [Test]
    public async Task IsSafeAssetPath_EmptyPath_TreatedAsDirectoryRequest()
    {
        await Assert.That(FurionPluginPaths.IsSafeAssetPath(string.Empty)).IsTrue();
        await Assert.That(FurionPluginPaths.IsSafeAssetPath("assets/site.css")).IsTrue();
        await Assert.That(FurionPluginPaths.IsSafeAssetPath("../escape.css")).IsFalse();
    }

    /// <summary>
    /// 验证 URL 路径放行查询串并拒绝穿越与绝对地址
    /// </summary>
    /// <param name="path">HTTP 相对路径</param>
    /// <param name="expected">是否安全</param>
    [Test]
    [Arguments("items?page=1", true)]
    [Arguments("items#section", true)]
    [Arguments("../escape", false)]
    [Arguments("http://evil.example/x", false)]
    [Arguments("/rooted", false)]
    public async Task IsSafeUrlPath_QueryAndTraversal(string path, bool expected)
        => await Assert.That(FurionPluginPaths.IsSafeUrlPath(path)).IsEqualTo(expected);

    /// <summary>
    /// 验证命令相对路径放行点段并拒绝穿越与盘符段
    /// </summary>
    /// <param name="path">待校验路径</param>
    /// <param name="expected">是否安全</param>
    [Test]
    [Arguments("runtime/agent", true)]
    [Arguments("./runtime/agent", true)]
    [Arguments("runtime/./agent", true)]
    [Arguments("../runtime/agent", false)]
    [Arguments("runtime/../agent", false)]
    [Arguments("C:/runtime/agent", false)]
    [Arguments("/usr/bin/env", false)]
    [Arguments("", false)]
    public async Task IsSafeCommandPath_ClassifiesAsDocumented(string path, bool expected)
        => await Assert.That(FurionPluginPaths.IsSafeCommandPath(path)).IsEqualTo(expected);

    /// <summary>
    /// 验证运行时宿主命令名不区分大小写
    /// </summary>
    [Test]
    public async Task IsRuntimeHostCommand_RecognizesDotnetOnly()
    {
        await Assert.That(FurionPluginPaths.IsRuntimeHostCommand("dotnet")).IsTrue();
        await Assert.That(FurionPluginPaths.IsRuntimeHostCommand("DOTNET.EXE")).IsTrue();
        await Assert.That(FurionPluginPaths.IsRuntimeHostCommand("runtime/agent")).IsFalse();
        await Assert.That(FurionPluginPaths.IsRuntimeHostCommand(" ")).IsFalse();
    }

    /// <summary>
    /// 验证含目录分隔符的命令按包内相对路径识别
    /// </summary>
    [Test]
    public async Task IsPackageRelativeCommand_DetectsSeparators()
    {
        await Assert.That(FurionPluginPaths.IsPackageRelativeCommand("runtime/agent")).IsTrue();
        await Assert.That(FurionPluginPaths.IsPackageRelativeCommand("runtime\\agent")).IsTrue();
        await Assert.That(FurionPluginPaths.IsPackageRelativeCommand("dotnet")).IsFalse();
        await Assert.That(FurionPluginPaths.IsPackageRelativeCommand("   ")).IsFalse();
    }

    /// <summary>
    /// 验证只含斜杠的子路径视为资源根
    /// </summary>
    [Test]
    public async Task IsRootRequest_RecognizesRootForms()
    {
        await Assert.That(FurionPluginPaths.IsRootRequest(null)).IsTrue();
        await Assert.That(FurionPluginPaths.IsRootRequest("")).IsTrue();
        await Assert.That(FurionPluginPaths.IsRootRequest("///")).IsTrue();
        await Assert.That(FurionPluginPaths.IsRootRequest("assets")).IsFalse();
    }

    /// <summary>
    /// 验证归档条目名拒绝空值、根路径与空段
    /// </summary>
    /// <param name="entryName">条目名</param>
    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("/absolute.dll")]
    [Arguments("empty//segment.dll")]
    [Arguments(@"empty\\segment.dll")]
    [Arguments("/")]
    public async Task IsSafeEntryName_EmptyOrRootedForms_Rejected(string? entryName)
        => await Assert.That(FurionPluginPaths.IsSafeEntryName(entryName!)).IsFalse();

    /// <summary>
    /// 验证归档条目名拒绝尾点、尾空格与不可打印字符
    /// </summary>
    /// <param name="entryName">条目名</param>
    [Test]
    [Arguments("dir./file.dll")]
    [Arguments("dir /file.dll")]
    [Arguments("nested/bad\u007Fname.dll")]
    [Arguments("nested/bad name\u0000.dll")]
    public async Task IsSafeEntryName_UnprintableOrTrailingForms_Rejected(string entryName)
        => await Assert.That(FurionPluginPaths.IsSafeEntryName(entryName)).IsFalse();

    /// <summary>
    /// 验证归档条目名拒绝扩充保留设备名
    /// </summary>
    /// <param name="entryName">条目名</param>
    [Test]
    [Arguments("CONIN$")]
    [Arguments("conout$.txt")]
    [Arguments("COM0")]
    [Arguments("lpt0.log")]
    [Arguments("nested/aux.tar.gz")]
    public async Task IsSafeEntryName_ReservedDeviceNames_Rejected(string entryName)
        => await Assert.That(FurionPluginPaths.IsSafeEntryName(entryName)).IsFalse();

    /// <summary>
    /// 验证目录条目允许以斜杠结尾
    /// </summary>
    [Test]
    public async Task IsSafeEntryName_DirectoryEntry_Accepted()
    {
        await Assert.That(FurionPluginPaths.IsSafeEntryName("wwwroot/")).IsTrue();
        await Assert.That(FurionPluginPaths.IsSafeEntryName("lib/net11.0/")).IsTrue();
        await Assert.That(FurionPluginPaths.IsSafeEntryName("wwwroot\\assets\\")).IsTrue();
    }

    /// <summary>
    /// 验证文件系统根目录也能作为包含判断的根
    /// </summary>
    [Test]
    public async Task IsWithin_FileSystemRoot_ContainsDescendants()
    {
        var root = Path.GetPathRoot(Path.GetFullPath(Environment.CurrentDirectory))!;
        var child = Path.Combine(root, "furion-within-check", "file.txt");

        await Assert.That(FurionPluginPaths.IsWithin(root, root)).IsTrue();
        await Assert.That(FurionPluginPaths.IsWithin(root, child)).IsTrue();
        await Assert.That(FurionPluginPaths.IsWithin(child, root)).IsFalse();
    }
}
