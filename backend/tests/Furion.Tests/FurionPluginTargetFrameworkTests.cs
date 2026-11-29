// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Loading;

namespace Furion.Tests;

/// <summary>
/// 插件目标框架兼容裁决测试
/// </summary>
/// <remarks>
/// 覆盖运行时框架名到目录名的映射、目录名形态判定、主版本兼容与选择优先级。
/// 兼容判定按最小主版本规则，netstandard 一律放行。
/// </remarks>
public sealed class FurionPluginTargetFrameworkTests
{
    /// <summary>
    /// 运行时框架名映射为目录名
    /// </summary>
    /// <param name="frameworkName">运行时框架名</param>
    /// <param name="expected">期望目录名</param>
    [Test]
    [Arguments(".NETCoreApp,Version=v11.0", "net11.0")]
    [Arguments(".NETCoreApp,Version=v8.0", "net8.0")]
    [Arguments(".NETStandard,Version=v2.1", "netstandard2.1")]
    [Arguments(".NETStandard,Version=v2.0", "netstandard2.0")]
    public async Task ParseFrameworkName_MapsRuntimeNames(string frameworkName, string? expected)
        => await Assert.That(FurionPluginTargetFramework.ParseFrameworkName(frameworkName)).IsEqualTo(expected);

    /// <summary>
    /// 无法解析的运行时框架名返回空
    /// </summary>
    /// <param name="frameworkName">运行时框架名</param>
    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments(".NETCoreApp")]
    [Arguments(".NETCoreApp,Version=")]
    public async Task ParseFrameworkName_Unparsable_ReturnsNull(string? frameworkName)
        => await Assert.That(FurionPluginTargetFramework.ParseFrameworkName(frameworkName)).IsNull();

    /// <summary>
    /// 目录名判定接受三种目标框架形态
    /// </summary>
    /// <param name="directoryName">目录名</param>
    [Test]
    [Arguments("net11")]
    [Arguments("net11.0")]
    [Arguments("net11.0-windows")]
    [Arguments("netstandard2.1")]
    [Arguments(" net11.0 ")]
    public async Task TryParse_TargetFrameworkNames_Accepted(string directoryName)
    {
        await Assert.That(FurionPluginTargetFramework.TryParse(directoryName, out var parsed)).IsTrue();
        await Assert.That(string.IsNullOrEmpty(parsed)).IsFalse();
    }

    /// <summary>
    /// 目录名判定拒绝非目标框架目录
    /// </summary>
    /// <param name="directoryName">目录名</param>
    [Test]
    [Arguments(null)]
    [Arguments("")]
    [Arguments("   ")]
    [Arguments("net")]
    [Arguments("netstandard")]
    [Arguments("netx.0")]
    [Arguments("net11.")]
    [Arguments("net11.0.1")]
    [Arguments("net11x")]
    [Arguments("lib")]
    public async Task TryParse_NonTargetFrameworkNames_Rejected(string? directoryName)
    {
        await Assert.That(FurionPluginTargetFramework.TryParse(directoryName, out var parsed)).IsFalse();
        await Assert.That(parsed).IsEqualTo(string.Empty);
    }

    /// <summary>
    /// 兼容判定按主版本不高于宿主放行
    /// </summary>
    /// <param name="targetFramework">候选目标框架</param>
    /// <param name="hostTargetFramework">宿主目标框架</param>
    /// <param name="expected">是否兼容</param>
    [Test]
    [Arguments("net11.0", "net11.0", true)]
    [Arguments("net8.0", "net11.0", true)]
    [Arguments("net2147483648", "net11.0", false)]
    [Arguments("netstandard2.1", "net11.0", true)]
    [Arguments("netstandard2.0", "net8.0", true)]
    [Arguments("net11.0", null, true)]
    public async Task IsCompatible_FollowsMajorVersionRule(string targetFramework, string? hostTargetFramework, bool expected)
        => await Assert.That(FurionPluginTargetFramework.IsCompatible(targetFramework, hostTargetFramework)).IsEqualTo(expected);

    /// <summary>
    /// 选择优先级为宿主同版本最优先，其次 netstandard
    /// </summary>
    /// <param name="targetFramework">候选目标框架</param>
    /// <param name="expected">期望优先级</param>
    [Test]
    [Arguments("net11.0", 0)]
    [Arguments("netstandard2.1", 1)]
    [Arguments("net8.0", 2)]
    [Arguments("net9.0", 2)]
    public async Task GetPriority_PreferredOrder(string targetFramework, int expected)
        => await Assert.That(FurionPluginTargetFramework.GetPriority(targetFramework, "net11.0")).IsEqualTo(expected);

    /// <summary>
    /// 宿主目标框架未知时按常规目标框架给优先级
    /// </summary>
    [Test]
    public async Task GetPriority_UnknownHostTargetFramework_ReturnsFallback()
    {
        await Assert.That(FurionPluginTargetFramework.GetPriority("netstandard2.0", null)).IsEqualTo(1);
        await Assert.That(FurionPluginTargetFramework.GetPriority("net11.0", null)).IsEqualTo(2);
    }

    /// <summary>
    /// 主版本号解析覆盖多位数与无数字两种情形
    /// </summary>
    /// <param name="targetFramework">目录名</param>
    /// <param name="expected">期望主版本号</param>
    [Test]
    [Arguments("net11.0", 11)]
    [Arguments("net8", 8)]
    [Arguments("net110.0", 110)]
    [Arguments("net2147483648", int.MaxValue)]
    [Arguments("netstandard2.1", 0)]
    [Arguments("net", 0)]
    public async Task GetMajorVersion_ParsesLeadingDigits(string targetFramework, int expected)
        => await Assert.That(FurionPluginTargetFramework.GetMajorVersion(targetFramework)).IsEqualTo(expected);

    /// <summary>
    /// 宿主目标框架按当前运行时解析且形态可被识别
    /// </summary>
    [Test]
    public async Task ResolveHostTargetFramework_ReturnsParsableName()
    {
        var hostTargetFramework = FurionPluginTargetFramework.ResolveHostTargetFramework();

        await Assert.That(hostTargetFramework).IsNotNull();
        await Assert.That(FurionPluginTargetFramework.TryParse(hostTargetFramework, out _)).IsTrue();
    }

    /// <summary>
    /// 目录名判定拒绝带非法平台后缀或空后缀的形态
    /// </summary>
    /// <param name="directoryName">目录名</param>
    [Test]
    [Arguments("net11.0-")]
    [Arguments("net11.0-../x")]
    [Arguments("net11.0-windows/../../x")]
    [Arguments("net11.0-windows.")]
    [Arguments("net11.0-汉")]
    public async Task TryParse_InvalidPlatformSuffix_Rejected(string directoryName)
        => await Assert.That(FurionPluginTargetFramework.TryParse(directoryName, out _)).IsFalse();

    /// <summary>
    /// 不含平台后缀的目标框架在任何宿主都兼容
    /// </summary>
    [Test]
    public async Task IsCompatible_PlatformNeutralLayer_AlwaysCompatible()
        => await Assert.That(FurionPluginTargetFramework.IsCompatible("net11.0", "net11.0")).IsTrue();

    /// <summary>
    /// 当前操作系统的平台层兼容
    /// </summary>
    [Test]
    public async Task IsCompatible_CurrentPlatformLayer_Compatible()
    {
        if (OperatingSystem.IsWindows())
        {
            await Assert.That(FurionPluginTargetFramework.IsCompatible("net11.0-windows", "net11.0")).IsTrue();
            return;
        }

        if (OperatingSystem.IsMacOS())
        {
            await Assert.That(FurionPluginTargetFramework.IsCompatible("net11.0-macos", "net11.0")).IsTrue();
            return;
        }

        await Assert.That(FurionPluginTargetFramework.IsCompatible("net11.0-linux", "net11.0")).IsTrue();
    }

    /// <summary>
    /// 其他操作系统的平台层不兼容
    /// </summary>
    /// <param name="candidate">候选目标框架</param>
    [Test]
    [Arguments("net11.0-windows")]
    [Arguments("net11.0-macos")]
    [Arguments("net11.0-android")]
    [Arguments("net11.0-ios")]
    public async Task IsCompatible_ForeignPlatformLayer_Incompatible(string candidate)
    {
        var hostPlatform = OperatingSystem.IsWindows() ? "windows" : OperatingSystem.IsMacOS() ? "macos" : "linux";
        if (candidate == "net11.0-" + hostPlatform)
        {
            return;
        }

        await Assert.That(FurionPluginTargetFramework.IsCompatible(candidate, "net11.0")).IsFalse();
    }

    /// <summary>
    /// 未实现的浏览器平台层在任何宿主都不兼容
    /// </summary>
    [Test]
    public async Task IsCompatible_BrowserLayer_RejectedEverywhere()
        => await Assert.That(FurionPluginTargetFramework.IsCompatible("net11.0-browser", "net11.0")).IsFalse();
}
