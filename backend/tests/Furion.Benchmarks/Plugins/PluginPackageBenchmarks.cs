// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BenchmarkDotNet.Attributes;
using Furion.Plugins.Manifest;
using Furion.Plugins.Packaging;
using System.IO.Compression;
using System.Text;
using System.Text.Json;

namespace Furion.Benchmarks.Plugins;

/// <summary>
/// 插件包读取基准，测从内存包读清单与解包要多久、分配多少内存
/// </summary>
/// <remarks>
/// 插件包是一个 zip 文件，里面装着清单、程序集和依赖描述。
/// 安全解包指解压时检查条目路径与大小，超出范围或超限的条目会被拒绝。
/// 基准只用内存里的包，不含磁盘读取。
/// 解包目标在收尾时整个删除。
/// 只在跑基准时使用，不参与产品运行。
/// </remarks>
[MemoryDiagnoser]
public class PluginPackageBenchmarks
{
    /// <summary>
    /// 打好的基准包字节
    /// </summary>
    private byte[] _package = [];

    /// <summary>
    /// 解包目标目录
    /// </summary>
    private string _extractDirectory = string.Empty;

    /// <summary>
    /// 基准开始前打出含清单与两个附属文件的包
    /// </summary>
    [GlobalSetup]
    public void Setup()
    {
        _extractDirectory = Path.Combine(Path.GetTempPath(), "furion-bench-package-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_extractDirectory);
        var manifest = new FurionPluginManifest
        {
            Id = "acme-bench-plugin",
            Name = "Acme Bench Plugin",
            Version = "2.4.1",
            Entry = "Acme.Bench.Plugin.dll"
        };
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(archive, FurionDefaults.ManifestFileName, JsonSerializer.Serialize(manifest));
            WriteEntry(archive, "Acme.Bench.Plugin.dll", "assembly-bytes");
            WriteEntry(archive, "Acme.Bench.Plugin.deps.json", "{}");
        }

        _package = buffer.ToArray();
    }

    /// <summary>
    /// 基准结束后删除解包目录
    /// </summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        TryDelete(_extractDirectory);
    }

    /// <summary>
    /// 尽力删除目录，删除本身失败不影响基准结论
    /// </summary>
    /// <remarks>
    /// 删除时忽略文件占用与权限异常。
    /// </remarks>
    /// <param name="directory">待删除目录</param>
    private static void TryDelete(string directory)
    {
        try
        {
            if (Directory.Exists(directory))
            {
                Directory.Delete(directory, recursive: true);
            }
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// 从包中读清单
    /// </summary>
    /// <returns>插件清单</returns>
    [Benchmark(Baseline = true)]
    public FurionPluginManifest ReadManifest()
    {
        using var package = new MemoryStream(_package, writable: false);
        return FurionPluginPackageReader.ReadManifest(package);
    }

    /// <summary>
    /// 从包中安全解包
    /// </summary>
    [Benchmark]
    public void ExtractTo()
    {
        using var package = new MemoryStream(_package, writable: false);
        FurionPluginPackageReader.ExtractTo(package, _extractDirectory, 64L * 1024 * 1024);
    }

    /// <summary>
    /// 写入一个文本包条目
    /// </summary>
    /// <param name="archive">包归档</param>
    /// <param name="path">条目路径</param>
    /// <param name="content">条目文本</param>
    private static void WriteEntry(ZipArchive archive, string path, string content)
    {
        var entry = archive.CreateEntry(path);
        using var writer = new StreamWriter(entry.Open(), new UTF8Encoding(false));
        writer.Write(content);
    }
}
