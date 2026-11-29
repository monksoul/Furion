// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Security.Cryptography;
using System.Text;

namespace Furion.Tests;

/// <summary>
/// 激活期完整性全量校验与分层表键口径的测试
/// </summary>
/// <remarks>
/// 覆盖除清单与入口外，表内其余随包文件也纳入激活校验，任一不符即拒。
/// 还覆盖多目标分层相对路径作为表键时命中正确，不误拒。
/// </remarks>
public sealed class FurionPackageIntegrityFullTests
{
    /// <summary>
    /// 表内旁路程序集被篡改时激活校验拒绝并给出这个文件相对路径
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
    /// 表内旁路资源文件缺失时激活校验拒绝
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
    /// 多目标分层入口与随包程序集全部匹配时校验通过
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
    /// 入口以分层相对路径登记在表中时正确命中，不因裸名错配误拒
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
        public void Dispose() => Directory.Delete(Environment.ContentRootPath, recursive: true);
    }
}
