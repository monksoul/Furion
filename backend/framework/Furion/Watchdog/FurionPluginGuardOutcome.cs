// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Watchdog;

/// <summary>
/// 插件边界调用的结局与耗时
/// </summary>
/// <param name="Status">结局分类</param>
/// <param name="Exception">失败异常，正常完成或取消时为空</param>
/// <param name="Elapsed">从开始到结束的实际耗时</param>
internal readonly record struct FurionPluginGuardOutcome(FurionPluginGuardStatus Status, Exception? Exception, TimeSpan Elapsed)
{
    /// <summary>
    /// 是否限时内正常完成
    /// </summary>
    public bool Succeeded => Status == FurionPluginGuardStatus.Completed;
}
