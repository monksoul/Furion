// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Benchmarks.Scale;

/// <summary>
/// 规模场景的工作量参数，控制每个场景跑多大数据量
/// </summary>
/// <remarks>
/// 规模指一次跑多少数据量，数字越大跑得越久。
/// 由命令行解析得到，未指定的项用内置默认值。
/// 内置默认值为事件 1 万订阅、发布 2 万次、请求 10 万、ALC 10 次与故障 5 秒 8 线程。
/// 只在排障或压测时调大。
/// </remarks>
/// <param name="Events">事件订阅者数量</param>
/// <param name="Publishes">单订阅者发布次数</param>
/// <param name="Requests">在途请求登记数量</param>
/// <param name="AlcRounds">ALC 回收重复轮数</param>
/// <param name="FaultSeconds">故障并发每阶段持续秒数</param>
/// <param name="FaultWorkers">故障并发工作线程数</param>
internal sealed record ScaleOptions(
    int Events,
    int Publishes,
    int Requests,
    int AlcRounds,
    int FaultSeconds,
    int FaultWorkers)
{
    /// <summary>
    /// 解析命令行参数，写法如 --events=100000，未写的项用内置规模
    /// </summary>
    /// <param name="args">命令行参数</param>
    /// <returns>规模参数</returns>
    public static ScaleOptions Parse(string[] args)
    {
        var events = 10_000;
        var publishes = 20_000;
        var requests = 100_000;
        var alcRounds = 10;
        var faultSeconds = 5;
        var faultWorkers = 8;

        foreach (var arg in args)
        {
            if (!arg.StartsWith("--", StringComparison.Ordinal) || !arg.Contains('='))
            {
                continue;
            }

            var pair = arg[2..].Split('=', 2);
            if (pair.Length != 2 || !int.TryParse(pair[1], out var value) || value <= 0)
            {
                continue;
            }

            switch (pair[0])
            {
                case "events": events = value; break;
                case "publishes": publishes = value; break;
                case "requests": requests = value; break;
                case "alc-rounds": alcRounds = value; break;
                case "fault-seconds": faultSeconds = value; break;
                case "fault-workers": faultWorkers = value; break;
            }
        }

        return new ScaleOptions(events, publishes, requests, alcRounds, faultSeconds, faultWorkers);
    }
}
