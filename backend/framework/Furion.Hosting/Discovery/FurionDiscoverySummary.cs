// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Discovery;

/// <summary>
/// 发现结果的汇总数量
/// </summary>
/// <remarks>
/// 总数等于生效、被覆盖与失败条数的总和。
/// </remarks>
/// <param name="Total">记录总数</param>
/// <param name="Active">生效条数</param>
/// <param name="Superseded">被覆盖条数</param>
/// <param name="Failed">失败条数</param>
/// <param name="GeneratedAtUtc">生成时刻，UTC</param>
public sealed record FurionDiscoverySummary(int Total, int Active, int Superseded, int Failed, DateTimeOffset GeneratedAtUtc);
