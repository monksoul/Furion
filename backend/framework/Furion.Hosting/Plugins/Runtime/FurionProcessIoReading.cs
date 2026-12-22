// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Runtime;

/// <summary>
/// 进程累计磁盘 IO 读数
/// </summary>
/// <remarks>
/// 字节数取进程启动以来的累计值。
/// 速率由调用方按相邻两次读数计算。
/// </remarks>
/// <param name="ReadBytes">累计读取字节数</param>
/// <param name="WriteBytes">累计写入字节数</param>
public readonly record struct FurionProcessIoReading(long ReadBytes, long WriteBytes);
