// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Options;

namespace Furion.Hosting;

/// <summary>
/// 已冻结配置的选项视图
/// </summary>
/// <remarks>
/// <see cref="IOptions{T}" />、<see cref="IOptionsSnapshot{T}" /> 与 <see cref="IOptionsMonitor{T}" /> 读到同一个冻结值。
/// 宿主选项在装配期冻结，不随配置源变化，变更通知恒为空。
/// 宿主另外登记原生 Configure 或 PostConfigure 时首次读取即抛出。
/// </remarks>
/// <typeparam name="T">选项类型</typeparam>
/// <param name="value">已冻结的选项实例</param>
/// <param name="services">服务提供程序，空时跳过原生配置检查，默认空</param>
internal sealed class FurionFrozenOptions<T>(T value, IServiceProvider? services = null) : IOptionsMonitor<T>, IOptionsSnapshot<T>
    where T : class
{
    /// <summary>
    /// 原生配置登记检查是否已执行，0 未执行，1 已执行
    /// </summary>
    private int _validated;

    /// <inheritdoc />
    public T CurrentValue => Resolve();

    /// <inheritdoc />
    public T Value => Resolve();

    /// <inheritdoc />
    public T Get(string? name) => Resolve();

    /// <summary>
    /// 读取冻结值，首次读取时校验没有宿主原生配置登记
    /// </summary>
    /// <returns>冻结的选项实例</returns>
    /// <exception cref="InvalidOperationException">宿主登记了该选项的原生 Configure 或 PostConfigure 时抛出</exception>
    private T Resolve()
    {
        EnsureNoNativeConfiguration();
        return value;
    }

    /// <summary>
    /// 拒绝宿主原生配置登记
    /// </summary>
    /// <exception cref="InvalidOperationException">存在原生配置登记时抛出</exception>
    /// <exception cref="OptionsValidationException">宿主校验器拒绝冻结值时抛出</exception>
    private void EnsureNoNativeConfiguration()
    {
        if (services is null || Volatile.Read(ref _validated) != 0)
        {
            return;
        }

        if (services.GetService<IConfigureOptions<T>>() is not null || services.GetService<IPostConfigureOptions<T>>() is not null)
        {
            throw new InvalidOperationException($"Option '{typeof(T).Name}' is frozen when AddFurion runs; a host Configure or PostConfigure registration for it would be silently ignored, so it is rejected. Pass overrides through AddFurion(configure) instead.");
        }

        var failures = new List<string>();
        foreach (var validator in services.GetServices<IValidateOptions<T>>())
        {
            var result = validator.Validate(Options.DefaultName, value);
            if (result.Failed)
            {
                failures.AddRange(result.Failures);
            }
        }

        if (failures.Count > 0)
        {
            throw new OptionsValidationException(Options.DefaultName, typeof(T), failures);
        }

        Interlocked.Exchange(ref _validated, 1);
    }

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
