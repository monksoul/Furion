// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Options;

namespace Furion.Hosting;

/// <summary>
/// 已冻结配置的选项视图
/// </summary>
/// <remarks>
/// 宿主选项在装配期冻结，不随配置源变化。
/// <see cref="IOptions{T}"/>、<see cref="IOptionsSnapshot{T}"/> 与 <see cref="IOptionsMonitor{T}"/> 读到同一个冻结值。
/// 变更通知恒为空。
/// </remarks>
/// <typeparam name="T">选项类型</typeparam>
/// <param name="value">已冻结的选项实例</param>
internal sealed class FurionFrozenOptions<T>(T value) : IOptionsMonitor<T>, IOptionsSnapshot<T>
    where T : class
{
    /// <inheritdoc />
    public T CurrentValue => value;

    /// <inheritdoc />
    public T Value => value;

    /// <inheritdoc />
    public T Get(string? name) => value;

    /// <summary>
    /// 订阅变更
    /// </summary>
    /// <remarks>
    /// 冻结值不会变化，监听器不会收到通知，返回的空订阅可安全释放。
    /// </remarks>
    /// <param name="listener">变更监听器</param>
    /// <returns>空订阅</returns>
    public IDisposable OnChange(Action<T, string?> listener) => NoopDisposable.Instance;

    /// <summary>
    /// 无可释放资源的订阅
    /// </summary>
    private sealed class NoopDisposable : IDisposable
    {
        /// <summary>
        /// 单例
        /// </summary>
        public static readonly NoopDisposable Instance = new();

        /// <summary>
        /// 初始化空订阅
        /// </summary>
        private NoopDisposable()
        {
        }

        /// <inheritdoc />
        public void Dispose()
        {
        }
    }
}
