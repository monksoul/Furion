// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.PluginCall;

/// <summary>
/// 插件调用链深度
/// </summary>
/// <remarks>
/// 记录当前请求处在第几层插件调用里。
/// 深度随异步调用链传播，请求结束即消失，不泄漏到别的请求。
/// 非插件调用请求的深度为零。
/// </remarks>
internal sealed class FurionPluginCallDepth
{
    /// <summary>
    /// 当前深度
    /// </summary>
    private readonly AsyncLocal<int> _current = new();

    /// <summary>
    /// 当前插件调用深度
    /// </summary>
    internal int Current => _current.Value;

    /// <summary>
    /// 进入指定深度
    /// </summary>
    /// <param name="depth">目标深度</param>
    /// <returns>深度作用域，释放即还原</returns>
    internal IDisposable Enter(int depth) => new FurionPluginCallDepthScope(this, depth);

    /// <summary>
    /// 把当前深度换成目标值
    /// </summary>
    /// <param name="depth">目标深度</param>
    /// <returns>切换前的深度</returns>
    private int Apply(int depth)
    {
        var previous = _current.Value;
        _current.Value = depth;
        return previous;
    }

    /// <summary>
    /// 插件调用深度作用域
    /// </summary>
    /// <remarks>
    /// 可以重复释放，嵌套作用域各自独立。
    /// </remarks>
    /// <param name="owner">深度承载者</param>
    /// <param name="depth">目标深度</param>
    private sealed class FurionPluginCallDepthScope(FurionPluginCallDepth owner, int depth) : IDisposable
    {
        /// <summary>
        /// 切换前的深度
        /// </summary>
        private readonly int _previous = owner.Apply(depth);

        /// <summary>
        /// 是否已释放
        /// </summary>
        private bool _disposed;

        /// <inheritdoc />
        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            owner.Apply(_previous);
        }
    }
}
