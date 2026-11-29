// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Events.Records;

/// <summary>
/// 按插件统计的事件投递情况
/// </summary>
/// <remarks>
/// 处理器数量就是订阅条数。
/// </remarks>
/// <param name="Published">这个插件发布的事件数</param>
/// <param name="Delivered">投递给这个插件的处理器且成功的次数</param>
/// <param name="Failed">投递给这个插件的处理器且失败的次数</param>
/// <param name="Canceled">投递给这个插件的处理器且被取消的次数</param>
/// <param name="Handlers">这个插件订阅的处理器数</param>
/// <param name="Partitions">这个插件当前占用的有序分区数</param>
public sealed record FurionEventDeliveryStatistics(long Published, long Delivered, long Failed, long Canceled, int Handlers, int Partitions);
