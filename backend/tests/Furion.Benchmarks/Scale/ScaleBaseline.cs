// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Globalization;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Furion.Benchmarks.Scale;

/// <summary>
/// 规模场景结果基线，把本次结果存下来并与上次结果对比
/// </summary>
/// <remarks>
/// 基线指上一次跑出来的性能数值，换机器后可以拿新结果与基线比较。
/// 每次跑完把各场景的耗时、每秒处理量、分配量等写进一个 JSON 文件。
/// 指定了旧基线时打印当前值相对旧值的倍数，耗时、吞吐、分配与 P99 超过倍数阈值，或驻留内存、2 代回收次数超过绝对增量阈值，都标 DRIFT。
/// 脚本默认按漂移判失败，直接调用本方法且 enforce 为 false 时只作提示。
/// 基线文件缺失或不是合法 JSON 时只打印提示，不判失败。
/// </remarks>
internal static class ScaleBaseline
{
    /// <summary>
    /// 默认漂移提示阈值
    /// </summary>
    private const double DefaultToleranceFactor = 3.0;

    /// <summary>
    /// 驻留内存判定的最小绝对增量
    /// </summary>
    /// <remarks>
    /// 驻留基数很小时比值没有意义，只有绝对增量也超过本值才算漂移。
    /// </remarks>
    private const long MinResidentGrowthBytes = 16 * 1024 * 1024;

    /// <summary>
    /// 2 代回收次数判定的最小绝对增量
    /// </summary>
    /// <remarks>
    /// 回收次数是小整数，比值噪声大，按绝对增量判定。
    /// </remarks>
    private const long MinGen2Growth = 10;

    /// <summary>
    /// 描述本次运行的平台与运行时
    /// </summary>
    /// <returns>操作系统、架构、运行时版本与处理器数的文本</returns>
    private static string DescribeRuntime() =>
        string.Create(
            CultureInfo.InvariantCulture,
            $"{RuntimeInformation.OSDescription} {RuntimeInformation.OSArchitecture}/{RuntimeInformation.ProcessArchitecture}, {RuntimeInformation.FrameworkDescription}, {Environment.ProcessorCount} CPU");

    /// <summary>
    /// 基线读写选项
    /// </summary>
    private static readonly JsonSerializerOptions s_serializerOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    /// <summary>
    /// 落盘结果并与基线比对
    /// </summary>
    /// <param name="results">场景结果</param>
    /// <param name="baselinePath">基线文件路径，为空时不比对</param>
    /// <param name="resultsPath">结果落盘路径，为空时不落盘</param>
    /// <param name="enforce">为真时把漂移判为失败，默认 false</param>
    /// <returns>没有漂移、未启用判定或无法比对时返回真</returns>
    /// <exception cref="ArgumentNullException">results 为 null 时抛出</exception>
    public static bool Compare(IReadOnlyList<ScaleResult> results, string? baselinePath, string? resultsPath, bool enforce = false)
    {
        ArgumentNullException.ThrowIfNull(results);
        var current = new ScaleBaselineDocument(
            DateTimeOffset.UtcNow.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            DescribeRuntime(),
            DefaultToleranceFactor,
            results.ToDictionary(
                static result => result.Name,
                static result => new ScaleBaselineEntry(
                    result.Elapsed.TotalSeconds,
                    result.OperationsPerSecond,
                    result.AllocatedBytes,
                    result.ResidentBytes,
                    result.Gen2,
                    result.P99Ms,
                    result.CpuPercent),
                StringComparer.Ordinal));

        if (!string.IsNullOrWhiteSpace(resultsPath))
        {
            WriteDocument(current, resultsPath);
            Console.WriteLine("SCALE_BASELINE recorded: " + resultsPath);
        }

        if (string.IsNullOrWhiteSpace(baselinePath) || !File.Exists(baselinePath))
        {
            if (enforce)
            {
                Console.Error.WriteLine("SCALE_BASELINE_MISSING: enforced runs require a readable baseline at " + (baselinePath ?? "<unset>") + ".");
                return false;
            }

            Console.WriteLine("SCALE_BASELINE no baseline file at " + (baselinePath ?? "<unset>") + "; recorded this run only.");
            return true;
        }

        ScaleBaselineDocument? baseline;
        try
        {
            baseline = JsonSerializer.Deserialize<ScaleBaselineDocument>(File.ReadAllText(baselinePath), s_serializerOptions);
        }
        catch (JsonException exception)
        {
            Console.Error.WriteLine("SCALE_BASELINE_INVALID: baseline file is not valid JSON: " + exception.Message);
            return !enforce;
        }

        if (baseline is null || baseline.Scenarios.Count == 0)
        {
            Console.Error.WriteLine("SCALE_BASELINE_EMPTY: baseline file has no scenario entries.");
            return !enforce;
        }

        if (enforce)
        {
            var missing = baseline.Scenarios.Keys.Except(results.Select(static result => result.Name), StringComparer.Ordinal).ToArray();
            var unknown = results.Select(static result => result.Name).Except(baseline.Scenarios.Keys, StringComparer.Ordinal).ToArray();
            if (missing.Length > 0 || unknown.Length > 0)
            {
                Console.Error.WriteLine("SCALE_BASELINE_SCENARIOS_MISMATCH: missing=[" + string.Join(", ", missing) + "] unknown=[" + string.Join(", ", unknown) + "]");
                return false;
            }
        }

        var drifted = PrintDrift(results, baseline, enforce);
        if (enforce && drifted.Count > 0)
        {
            Console.Error.WriteLine("SCALE_BASELINE_DRIFTED: " + string.Join(", ", drifted));
            return false;
        }

        return true;
    }

    /// <summary>
    /// 打印结果相对基线的漂移
    /// </summary>
    /// <param name="results">场景结果</param>
    /// <param name="baseline">基线文档</param>
    /// <param name="enforce">为真时把漂移判为失败</param>
    /// <returns>出现漂移的场景名清单</returns>
    private static List<string> PrintDrift(IReadOnlyList<ScaleResult> results, ScaleBaselineDocument baseline, bool enforce)
    {
        Console.WriteLine();
        Console.WriteLine("SCALE_BASELINE drift is " + (enforce ? "enforced and fails the run" : "advisory and never fails the run")
            + "; a ratio above the factor " + baseline.ToleranceFactor.ToString("F1", CultureInfo.InvariantCulture) + " is marked DRIFT.");
        var drifted = new List<string>();
        Console.WriteLine($"{"scenario",-24} {"elapsed x",10} {"ops/sec x",10} {"alloc x",10} {"resident x",10} {"gen2",8} {"p99 x",9} {"cpu",6} {"note",6}");
        foreach (var result in results)
        {
            if (!baseline.Scenarios.TryGetValue(result.Name, out var entry))
            {
                continue;
            }

            var elapsedRatio = SafeRatio(result.Elapsed.TotalSeconds, entry.ElapsedSeconds);
            var operationsRatio = SafeRatio(result.OperationsPerSecond, entry.OperationsPerSecond);
            var allocatedRatio = result.AllocatedBytes is long allocated && entry.AllocatedBytes is long referenceAllocated
                ? SafeRatio(allocated, referenceAllocated)
                : null;
            var residentRatio = SafeRatio(result.ResidentBytes, entry.ResidentBytes);
            var p99Ratio = result.P99Ms is double p99 && entry.P99Ms is double referenceP99 ? SafeRatio(p99, referenceP99) : null;
            var residentGrowth = result.ResidentBytes - entry.ResidentBytes;
            var residentLimit = Math.Max(MinResidentGrowthBytes, (long)(entry.ResidentBytes * (baseline.ToleranceFactor - 1)));
            var gen2Limit = entry.Gen2 + Math.Max(MinGen2Growth, entry.Gen2);
            var cpuDrift = result.CpuPercent is double cpu && entry.CpuPercent is double referenceCpu && referenceCpu > 0
                && cpu > referenceCpu * baseline.ToleranceFactor;
            var drift = elapsedRatio is double elapsed && elapsed > baseline.ToleranceFactor
                || allocatedRatio is double allocation && allocation > baseline.ToleranceFactor
                || operationsRatio is double operations && operations < 1.0 / baseline.ToleranceFactor
                || p99Ratio is double latency && latency > baseline.ToleranceFactor
                || residentGrowth > residentLimit
                || result.Gen2 > gen2Limit
                || cpuDrift;

            var cpuText = result.CpuPercent is double actualCpu ? actualCpu.ToString("F2", CultureInfo.InvariantCulture) : "-";
            Console.WriteLine($"{result.Name,-24} {Format(elapsedRatio),10} {Format(operationsRatio),10} {Format(allocatedRatio),10} {Format(residentRatio),10} {result.Gen2,8:N0} {Format(p99Ratio),9} {cpuText,6} {(drift ? "DRIFT" : "ok"),6}");
            if (drift)
            {
                drifted.Add(result.Name);
            }
        }

        Console.WriteLine();
        return drifted;
    }

    /// <summary>
    /// 计算相对基线的比值，基数为零或负时返回空
    /// </summary>
    /// <param name="value">待比较的值</param>
    /// <param name="reference">基线值</param>
    /// <returns>比值，无法比较时为空</returns>
    private static double? SafeRatio(double value, double reference) => reference > 0 ? value / reference : null;

    /// <summary>
    /// 按两位小数格式化比值，为空时输出短横线
    /// </summary>
    /// <param name="ratio">比值</param>
    /// <returns>格式化文本</returns>
    private static string Format(double? ratio) => ratio is double value ? value.ToString("F2", CultureInfo.InvariantCulture) : "-";

    /// <summary>
    /// 把基线文档写到磁盘，必要时创建目录
    /// </summary>
    /// <param name="document">基线文档</param>
    /// <param name="path">目标路径</param>
    private static void WriteDocument(ScaleBaselineDocument document, string path)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(path));
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        File.WriteAllText(path, JsonSerializer.Serialize(document, s_serializerOptions));
    }
}

/// <summary>
/// 一次保存下来的规模场景基线，整体序列化成一个 JSON 文件
/// </summary>
/// <remarks>
/// 一个文件装下所有场景的基线值，下次运行时读出来逐项对比。
/// </remarks>
/// <param name="CapturedAt">采集当天日期</param>
/// <param name="Source">采集来源标记</param>
/// <param name="ToleranceFactor">漂移提示倍数阈值，默认 3 倍</param>
/// <param name="Scenarios">场景名到对应场景基线值的映射</param>
internal sealed record ScaleBaselineDocument(
    string CapturedAt,
    string Source,
    double ToleranceFactor,
    Dictionary<string, ScaleBaselineEntry> Scenarios);

/// <summary>
/// 单个场景在上次机器上测得的各项性能基线值
/// </summary>
/// <remarks>
/// 各列与 ScaleResult 的采集列一一对应，用不到的列留空。
/// </remarks>
/// <param name="ElapsedSeconds">总耗时秒</param>
/// <param name="OperationsPerSecond">每秒处理条目数</param>
/// <param name="AllocatedBytes">总分配字节</param>
/// <param name="ResidentBytes">结束后驻留托管字节</param>
/// <param name="Gen2">2 代 GC 次数</param>
/// <param name="P99Ms">99 分位延迟毫秒</param>
/// <param name="CpuPercent">空闲窗口进程 CPU 占比百分比</param>
internal sealed record ScaleBaselineEntry(
    double ElapsedSeconds,
    double OperationsPerSecond,
    long? AllocatedBytes,
    long ResidentBytes,
    long Gen2,
    double? P99Ms,
    double? CpuPercent);
