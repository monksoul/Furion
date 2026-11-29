// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Diagnostics;

/// <summary>
/// 当前正在处理的插件标识
/// </summary>
internal static class FurionAmbientPluginContext
{
    /// <summary>
    /// 当前插件标识
    /// </summary>
    private static readonly AsyncLocal<string?> s_current = new();

    /// <summary>
    /// 取当前插件标识
    /// </summary>
    /// <returns>当前插件标识，不在插件上下文时为空</returns>
    public static string? GetPluginId() => s_current.Value;

    /// <summary>
    /// 在指定插件上下文执行动作，退出时还原
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="action">要执行的动作</param>
    /// <exception cref="ArgumentNullException">插件标识或动作为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public static void Run(string pluginId, Action action)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(action);
        var previous = s_current.Value;
        s_current.Value = pluginId;
        try
        {
            action();
        }
        finally
        {
            s_current.Value = previous;
        }
    }

    /// <summary>
    /// 在指定插件上下文执行异步动作，退出时还原
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="action">要执行的异步动作</param>
    /// <exception cref="ArgumentNullException">插件标识或动作为空时抛出</exception>
    /// <exception cref="ArgumentException">插件标识为空或只含空白时抛出</exception>
    public static async Task RunAsync(string pluginId, Func<Task> action)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pluginId);
        ArgumentNullException.ThrowIfNull(action);
        var previous = s_current.Value;
        s_current.Value = pluginId;
        try
        {
            await action().ConfigureAwait(false);
        }
        finally
        {
            s_current.Value = previous;
        }
    }
}
