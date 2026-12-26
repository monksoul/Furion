// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Security.Cryptography;
using System.Text;

namespace Furion.Tests;

/// <summary>
/// 激活期完整性全量校验与分层表键测试
/// </summary>
/// <remarks>
/// 覆盖除清单与入口外，表内其余随包文件也纳入激活校验，任一不符即拒。
/// 还覆盖多目标分层相对路径作为表键时命中正确，不误拒。
/// </remarks>
public sealed class FurionPackageIntegrityFullTests
{
    /// <summary>
    /// 验证表内随包程序集被篡改时校验拒绝并给出相对路径
    /// </summary>
    [Test]
    public async Task Verify_TamperedSideAssembly_RejectedWithSideFile()
    {
        using var context = new FullIntegrityContext();
        var installPath = context.CreateInstall(
            "furion-plugin.json", "{}",
            "demo.dll", "entry",
            "lib/net11.0/Side.dll", "side");
        var table = TableOf(installPath, "furion-plugin.json", "demo.dll", "lib/net11.0/Side.dll");

        File.WriteAllText(Path.Combine(installPath, "lib", "net11.0", "Side.dll"), "tampered");

        var ok = FurionPackageIntegrity.Verify(installPath, "demo.dll", table, out var mismatch);

        await Assert.That(ok).IsFalse();
        await Assert.That(mismatch).IsEqualTo("lib/net11.0/Side.dll");
    }

    /// <summary>
    /// 验证表内随包资源文件缺失时校验拒绝
    /// </summary>
    [Test]
    public async Task Verify_MissingSideResource_Rejected()
    {
        using var context = new FullIntegrityContext();
        var installPath = context.CreateInstall(
            "furion-plugin.json", "{}",
            "demo.dll", "entry");
        var table = TableOf(installPath, "furion-plugin.json", "demo.dll");
        table["views/Home.dll"] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes("views")));

        var ok = FurionPackageIntegrity.Verify(installPath, "demo.dll", table, out var mismatch);

        await Assert.That(ok).IsFalse();
        await Assert.That(mismatch).IsEqualTo("views/Home.dll");
    }

    /// <summary>
    /// 验证多目标分层入口与随包程序集全部匹配时校验通过
    /// </summary>
    [Test]
    public async Task Verify_LayeredEntryAndSideAssembly_AllMatch_Passes()
    {
        using var context = new FullIntegrityContext();
        var installPath = context.CreateInstall(
            "furion-plugin.json", "{}",
            "lib/net11.0/demo.dll", "entry",
            "lib/net11.0/Side.dll", "side");
        var table = TableOf(installPath, "furion-plugin.json", "lib/net11.0/demo.dll", "lib/net11.0/Side.dll");

        var ok = FurionPackageIntegrity.Verify(installPath, "lib/net11.0/demo.dll", table, out var mismatch);

        await Assert.That(ok).IsTrue();
        await Assert.That(mismatch).IsNull();
    }

    /// <summary>
    /// 验证分层入口表键正确命中且不因裸名误拒
    /// </summary>
    [Test]
    public async Task Verify_LayeredEntryKey_HitsCorrectly()
    {
        using var context = new FullIntegrityContext();
        var installPath = context.CreateInstall(
            "furion-plugin.json", "{}",
            "lib/net11.0/demo.dll", "entry");
        var table = TableOf(installPath, "furion-plugin.json", "lib/net11.0/demo.dll");

        var ok = FurionPackageIntegrity.Verify(installPath, "lib/net11.0/demo.dll", table, out var mismatch);

        await Assert.That(ok).IsTrue();
        await Assert.That(mismatch).IsNull();
    }

    /// <summary>
    /// 验证大小写敏感平台上未登记的大小写变体文件被拒绝
    /// </summary>
    [Test]
    public async Task Verify_ExtraLoadableFile_CaseVariantOnCaseSensitivePlatform_Rejected()
    {
        Skip.Unless(OperatingSystem.IsLinux(), "Case-sensitive filesystem semantics are only exercised on Linux.");

        using var context = new FullIntegrityContext();
        var installPath = context.CreateInstall(
            "furion-plugin.json", "{}",
            "demo.dll", "entry");
        var table = TableOf(installPath, "furion-plugin.json", "demo.dll");
        await File.WriteAllTextAsync(Path.Combine(installPath, "Demo.dll"), "extra");

        var ok = FurionPackageIntegrity.Verify(installPath, "demo.dll", table, out var mismatch);

        await Assert.That(ok).IsFalse();
        await Assert.That(mismatch).IsEqualTo("Demo.dll");
    }

    /// <summary>
    /// 验证多个文件同时被篡改时给出表内首个
    /// </summary>
    [Test]
    public async Task Verify_MultipleTamperedFiles_ReportsFirstRegistered()
    {
        using var context = new FullIntegrityContext();
        var installPath = context.CreateInstall(
            "furion-plugin.json", "{}",
            "demo.dll", "entry",
            "lib/net11.0/A.dll", "a",
            "lib/net11.0/B.dll", "b");
        var table = new SortedDictionary<string, string>(
            TableOf(installPath, "furion-plugin.json", "demo.dll", "lib/net11.0/A.dll", "lib/net11.0/B.dll"),
            StringComparer.Ordinal);

        File.WriteAllText(Path.Combine(installPath, "lib", "net11.0", "A.dll"), "tampered");
        File.WriteAllText(Path.Combine(installPath, "lib", "net11.0", "B.dll"), "tampered");

        var ok = FurionPackageIntegrity.Verify(installPath, "demo.dll", table, out var mismatch);

        await Assert.That(ok).IsFalse();
        await Assert.That(mismatch).IsEqualTo("lib/net11.0/A.dll");
    }

    /// <summary>
    /// 验证大量文件里单个被篡改时给出该文件
    /// </summary>
    [Test]
    public async Task Verify_ManyFilesWithSingleTampered_ReportsThatFile()
    {
        using var context = new FullIntegrityContext();
        var installPath = context.CreateInstall("furion-plugin.json", "{}", "demo.dll", "entry");
        var assets = Path.Combine(installPath, "assets");
        Directory.CreateDirectory(assets);
        var names = new List<string> { "furion-plugin.json", "demo.dll" };
        for (var index = 0; index < 64; index++)
        {
            var name = $"assets/file{index:D3}.txt";
            File.WriteAllText(Path.Combine(assets, $"file{index:D3}.txt"), name);
            names.Add(name);
        }

        var table = TableOf(installPath, [.. names]);
        File.WriteAllText(Path.Combine(assets, "file042.txt"), "tampered");

        var ok = FurionPackageIntegrity.Verify(installPath, "demo.dll", table, out var mismatch);

        await Assert.That(ok).IsFalse();
        await Assert.That(mismatch).IsEqualTo("assets/file042.txt");
    }

    /// <summary>
    /// 验证大量文件全部匹配时校验通过
    /// </summary>
    [Test]
    public async Task Verify_ManyFilesAllMatch_Passes()
    {
        using var context = new FullIntegrityContext();
        var installPath = context.CreateInstall("furion-plugin.json", "{}", "demo.dll", "entry");
        var assets = Path.Combine(installPath, "assets");
        Directory.CreateDirectory(assets);
        var names = new List<string> { "furion-plugin.json", "demo.dll" };
        for (var index = 0; index < 64; index++)
        {
            var name = $"assets/file{index:D3}.txt";
            File.WriteAllText(Path.Combine(assets, $"file{index:D3}.txt"), name);
            names.Add(name);
        }

        var ok = FurionPackageIntegrity.Verify(installPath, "demo.dll", TableOf(installPath, [.. names]), out var mismatch);

        await Assert.That(ok).IsTrue();
        await Assert.That(mismatch).IsNull();
    }

    /// <summary>
    /// 按磁盘文件计算哈希表
    /// </summary>
    /// <param name="installPath">安装目录</param>
    /// <param name="files">相对文件名，正斜杠分隔</param>
    /// <returns>哈希表</returns>
    private static Dictionary<string, string> TableOf(string installPath, params string[] files)
    {
        var table = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in files)
        {
            var physical = file.Replace('/', Path.DirectorySeparatorChar);
            table[file] = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(installPath, physical))));
        }

        return table;
    }

    /// <summary>
    /// 全量完整性测试的夹具
    /// </summary>
    /// <remarks>
    /// 创建可写临时目录与假宿主环境，结束时递归删除目录。
    /// 提供分层安装目录搭建。
    /// </remarks>
    private sealed class FullIntegrityContext : IDisposable
    {
        /// <summary>
        /// 初始化全量完整性测试上下文
        /// </summary>
        public FullIntegrityContext() => Environment = new TestHelpers.FakeEnvironment(TestHelpers.CreateTempDirectory());

        /// <summary>
        /// 宿主环境
        /// </summary>
        public TestHelpers.FakeEnvironment Environment { get; }

        /// <summary>
        /// 创建安装目录与分层文件
        /// </summary>
        /// <param name="pathContentPairs">相对路径与内容对</param>
        /// <returns>安装目录</returns>
        public string CreateInstall(params string[] pathContentPairs)
        {
            var installPath = Path.Combine(Environment.ContentRootPath, "install");
            Directory.CreateDirectory(installPath);
            for (var i = 0; i < pathContentPairs.Length; i += 2)
            {
                var physical = Path.Combine(installPath, pathContentPairs[i].Replace('/', Path.DirectorySeparatorChar));
                Directory.CreateDirectory(Path.GetDirectoryName(physical)!);
                File.WriteAllText(physical, pathContentPairs[i + 1]);
            }

            return installPath;
        }

        /// <inheritdoc />
        public void Dispose() => TestHelpers.TryDeleteDirectory(Environment.ContentRootPath, wait: true);
    }
}
