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
    /// 当前异步流的插件回调作用域，默认空
    /// </summary>
    private static readonly AsyncLocal<ScopeState?> s_state = new();

    /// <summary>
    /// 是否正在运行插件代码
    /// </summary>
    public static bool IsActive => s_state.Value?.IsActive == true;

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
        var state = new ScopeState(s_state.Value);
        s_state.Value = state;
        return new Scope(state, state.Parent);
    }

    /// <summary>
    /// 一次进入插件回调时建立的作用域状态
    /// </summary>
    /// <param name="parent">外层回调状态，没有外层时为空</param>
    private sealed class ScopeState(ScopeState? parent)
    {
        /// <summary>
        /// 外层回调状态
        /// </summary>
        public ScopeState? Parent { get; } = parent;

        /// <summary>
        /// 当前作用域是否仍有效，默认真
        /// </summary>
        private int _active = 1;

        /// <summary>
        /// 当前作用域或外层作用域是否仍有效
        /// </summary>
        public bool IsActive => Volatile.Read(ref _active) != 0 || Parent is { IsActive: true };

        /// <summary>
        /// 结束当前作用域
        /// </summary>
        public void Exit() => Volatile.Write(ref _active, 0);
    }

    /// <summary>
    /// 插件代码标记作用域
    /// </summary>
    /// <param name="state">本次进入建立的作用域状态</param>
    /// <param name="previous">进入前的作用域状态</param>
    private sealed class Scope(ScopeState state, ScopeState? previous) : IDisposable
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
                state.Exit();
                s_state.Value = previous;
            }
        }
    }
}
