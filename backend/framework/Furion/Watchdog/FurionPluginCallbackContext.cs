// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Watchdog;

/// <summary>
/// 插件代码运行标记
/// </summary>
/// <remarks>
/// 标记只在当前插件回调内有效。
/// 插件代码执行期解析宿主控制面服务会被拒绝。
/// </remarks>
internal static class FurionPluginCallbackContext
{
    /// <summary>
    /// 回调嵌套层数，零表示不在插件代码里
    /// </summary>
    private static readonly AsyncLocal<int> s_depth = new();

    /// <summary>
    /// 是否正在运行插件代码
    /// </summary>
    public static bool IsActive => s_depth.Value > 0;

    /// <summary>
    /// 在插件代码标记内执行异步回调
    /// </summary>
    /// <param name="work">插件代码</param>
    /// <exception cref="ArgumentNullException">回调为空时抛出</exception>
    public static async Task RunAsync(Func<Task> work)
    {
        ArgumentNullException.ThrowIfNull(work);
        using var scope = Enter();
        await work().ConfigureAwait(false);
    }

    /// <summary>
    /// 在插件代码标记内执行同步回调
    /// </summary>
    /// <param name="work">插件代码</param>
    /// <exception cref="ArgumentNullException">回调为空时抛出</exception>
    public static void Run(Action work)
    {
        ArgumentNullException.ThrowIfNull(work);
        using var scope = Enter();
        work();
    }

    /// <summary>
    /// 进入插件代码标记
    /// </summary>
    /// <returns>离开时恢复的标记作用域</returns>
    private static IDisposable Enter()
    {
        s_depth.Value++;
        return new Scope();
    }

    /// <summary>
    /// 插件代码标记作用域
    /// </summary>
    private sealed class Scope : IDisposable
    {
        /// <summary>
        /// 是否已恢复
        /// </summary>
        private int _disposed;

        /// <inheritdoc />
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) == 0)
            {
                s_depth.Value--;
            }
        }
    }
}
