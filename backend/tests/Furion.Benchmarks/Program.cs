// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using BenchmarkDotNet.Configs;
using BenchmarkDotNet.Running;
using Furion.Benchmarks.Scale;

namespace Furion.Benchmarks;

/// <summary>
/// 性能基准测试的启动入口
/// </summary>
/// <remarks>
/// 微基准指单个操作重复跑很多次，测每次的耗时与内存分配。
/// 不带参数时交给 BenchmarkDotNet 跑全部微基准。
/// 首参数为 scale 时跑万级数据量的端到端规模场景，检查长到万级后不残留、不空转。
/// 微基准结果输出到程序目录下的 BenchmarkDotNet.Artifacts 文件夹。
/// </remarks>
internal static class Program
{
    /// <summary>
    /// 程序入口
    /// </summary>
    /// <param name="args">命令行参数，scale 走规模场景，其余透传给 BenchmarkDotNet</param>
    private static void Main(string[] args)
    {
        if (args.Length > 0 && string.Equals(args[0], "scale", StringComparison.OrdinalIgnoreCase))
        {
            ScaleScenarios.Run(args.AsSpan(1).ToArray());
            return;
        }

        var artifactsPath = Path.Combine(AppContext.BaseDirectory, "BenchmarkDotNet.Artifacts");
        var config = DefaultConfig.Instance.WithArtifactsPath(artifactsPath);
        BenchmarkSwitcher.FromAssembly(typeof(Program).Assembly).Run(args, config);
    }
}
