// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Modules;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace Furion.TestPlugin;

/// <summary>
/// 运行时验收用的测试模块
/// </summary>
/// <remarks>
/// 注册一个返回 hello 的 HTTP 端点。
/// 并注册一个一直空闲的后台服务。
/// 释放时向插件目录的 sequence-marker.txt 追加 module 段。
/// </remarks>
public sealed class FurionTestPluginModule : IFurionModule, IDisposable
{
    /// <inheritdoc />
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        context.Services.AddHostedService<IdleBackgroundService>();
        context.Services.AddSingleton<ContainerDisposeProbe>();

        context.Services.AddOptions();
    }

    /// <inheritdoc />
    public void ConfigureApp(FurionModuleAppContext context)
    {
        context.App.MapGet("furion-test-hello", static () => new { Message = "hello" });
    }

    /// <summary>
    /// 释放模块并记录释放次序
    /// </summary>
    public void Dispose()
    {
        var directory = Path.GetDirectoryName(typeof(FurionTestPluginModule).Assembly.Location)!;
        File.AppendAllText(Path.Combine(directory, "sequence-marker.txt"), "module;");
    }

    /// <summary>
    /// 一直空闲直到停止的后台服务
    /// </summary>
    /// <remarks>
    /// 继承 BackgroundService，ExecuteAsync 一直等待停止令牌。
    /// 插件卸载时后台服务会被停止，检查没有残留。
    /// </remarks>
    private sealed class IdleBackgroundService : BackgroundService
    {
        /// <inheritdoc />
        public override Task StartAsync(CancellationToken cancellationToken)
        {
            var directory = Path.GetDirectoryName(typeof(IdleBackgroundService).Assembly.Location)!;
            var marker = File.Exists(Path.Combine(directory, "started.txt")) ? "after-entry" : "before-entry";
            File.WriteAllText(Path.Combine(directory, "hosted-started.txt"), marker);
            return base.StartAsync(cancellationToken);
        }

        /// <inheritdoc />
        protected override Task ExecuteAsync(CancellationToken stoppingToken) =>
            Task.Delay(Timeout.InfiniteTimeSpan, stoppingToken)
                .ContinueWith(static _ => { }, TaskContinuationOptions.OnlyOnCanceled);
    }
}
