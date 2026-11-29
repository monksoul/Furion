// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Web.Authentication;

/// <summary>
/// 请求级认证签发授权的宿主实现
/// </summary>
/// <remarks>
/// 同请求共享，跨请求隔离，请求作用域释放即失效。
/// 只有大脑内部能开启授权，插件经公开契约只能读取状态。
/// </remarks>
internal sealed class FurionAuthenticationGrantAccessor : IFurionAuthenticationGrantAccessor, IDisposable
{
    /// <summary>
    /// 当前授权嵌套深度
    /// </summary>
    private int _depth;

    /// <summary>
    /// 请求作用域是否已释放
    /// </summary>
    private volatile bool _disposed;

    /// <inheritdoc />
    public bool IsActive => !_disposed && Volatile.Read(ref _depth) > 0;

    /// <summary>
    /// 进入一次认证方式调用授权
    /// </summary>
    /// <returns>授权作用域，释放即退出</returns>
    /// <exception cref="ObjectDisposedException">请求作用域已释放时抛出</exception>
    internal IDisposable Begin()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        Interlocked.Increment(ref _depth);
        return new GrantScope(this);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Volatile.Write(ref _depth, 0);
    }

    /// <summary>
    /// 一次认证方式调用授权的作用域
    /// </summary>
    /// <remarks>
    /// 重复释放无动作。
    /// </remarks>
    /// <param name="owner">授权实例</param>
    private sealed class GrantScope(FurionAuthenticationGrantAccessor owner) : IDisposable
    {
        /// <summary>
        /// 是否已释放
        /// </summary>
        private int _disposed;

        /// <inheritdoc />
        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            Interlocked.Decrement(ref owner._depth);
        }
    }
}
