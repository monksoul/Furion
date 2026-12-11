// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Storage;

/// <summary>
/// 插件目录残留清扫结果
/// </summary>
/// <remarks>
/// 仍被占用的目录留待下次清扫。
/// 为崩溃恢复保留的备份单独计数。
/// </remarks>
/// <param name="Swept">已删除的目录数</param>
/// <param name="Skipped">删除失败或跳过的目录数</param>
/// <param name="Preserved">为崩溃恢复保留的备份目录数，默认 0</param>
/// <param name="Unmanifested">缺少清单而未清理的孤儿目录数，默认 0</param>
internal readonly record struct FurionStorageSweepResult(int Swept, int Skipped, int Preserved = 0, int Unmanifested = 0);
