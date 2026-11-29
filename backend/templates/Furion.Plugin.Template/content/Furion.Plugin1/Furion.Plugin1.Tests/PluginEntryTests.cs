// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Events;
using Furion.Plugins.Manifest;
using Furion.Plugins.Registry;
using Furion.Plugins.Runtime;
using Furion.Plugins.Scope;
using Microsoft.Extensions.Logging;

namespace Furion.Plugin1.Tests;

/// <summary>
/// 插件入口契约最小验收
/// </summary>
/// <remarks>
/// 入口必须是非抽象、实现 IFurionPlugin、有公开无参构造的类型。
/// 入口在运行时上下文下完成启动与停止，大脑把取消令牌原样传入。
/// </remarks>
public sealed class PluginEntryTests
{
    /// <summary>
    /// 模板测试超时上限
    /// </summary>
    private const int TestTimeoutMilliseconds = 30_000;

    /// <summary>
    /// 入口类型必须可被大脑激活规则发现
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(TestTimeoutMilliseconds)]
    public async Task Entry_type_implements_contract_with_public_parameterless_constructor(CancellationToken cancellationToken)
    {
        var entryType = typeof(Plugin);

        await Assert.That(entryType.IsAbstract).IsFalse();
        await Assert.That(typeof(IFurionPlugin).IsAssignableFrom(entryType)).IsTrue();
        await Assert.That(entryType.GetConstructor(Type.EmptyTypes)).IsNotNull();
    }

    /// <summary>
    /// 入口在运行时上下文下完成启动与停止
    /// </summary>
    /// <remarks>
    /// 大脑在激活与停用插件时调用这两个入口。
    /// 有效令牌与已请求取消的令牌都要原样传入并完成，入口不得改动调用方令牌。
    /// </remarks>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    [Timeout(TestTimeoutMilliseconds)]
    public async Task Entry_StartAndStop_RunWithPluginContext(CancellationToken cancellationToken)
    {
        var entry = new Plugin();
        var context = new StubPluginContext();
        using var cancellation = new CancellationTokenSource();

        await entry.StartAsync(context, cancellationToken);
        await entry.StopAsync(context, cancellationToken);
        await entry.StartAsync(context, cancellation.Token);
        await entry.StopAsync(context, cancellation.Token);
        await Assert.That(cancellation.IsCancellationRequested).IsFalse().Because("The entry must not cancel the token the brain passes in.");

        using var canceled = new CancellationTokenSource();
        canceled.Cancel();
        await entry.StartAsync(context, canceled.Token);
        await entry.StopAsync(context, canceled.Token);
    }

    /// <summary>
    /// 只回答契约标识的插件上下文桩
    /// </summary>
    /// <remarks>
    /// 模板入口在启动与停止阶段不得依赖上下文里的运行时服务。
    /// 未用到的成员返回空，入口一旦访问就会以空引用失败并暴露越界依赖。
    /// </remarks>
    private sealed class StubPluginContext : IFurionPluginContext
    {
        /// <inheritdoc />
        public string PluginId => "acme-plugin1";

        /// <inheritdoc />
        public FurionPluginManifest Manifest { get; } = new() { Id = "acme-plugin1", Name = "Acme Plugin", Version = "1.0.0" };

        /// <inheritdoc />
        public IFurionPluginEnvironment Environment => null!;

        /// <inheritdoc />
        public IServiceProvider Services => null!;

        /// <inheritdoc />
        public ILogger Logger => null!;

        /// <inheritdoc />
        public IFurionEventBus EventBus => null!;

        /// <inheritdoc />
        public IFurionPluginResourceLedger Resources => null!;
    }
}
