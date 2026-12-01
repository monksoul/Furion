// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

extern alias FurionPack;
using FurionPack::Furion.Pack;

namespace Furion.Tests;

/// <summary>
/// 打包期进程内卸载风险检查测试
/// </summary>
/// <remarks>
/// 原生导入、COM 导入与动态调用运行时会阻止插件装载上下文回收。
/// 打包器只提示并给出改用可释放句柄或进程型插件的建议，不阻断打包。
/// </remarks>
public sealed class FurionRuntimeRiskInspectorTests : IDisposable
{
    /// <summary>
    /// 测试工作目录
    /// </summary>
    private readonly string _work = TestHelpers.CreateTempDirectory();

    /// <inheritdoc />
    public void Dispose() => TestHelpers.TryDeleteDirectory(_work);

    /// <summary>
    /// 验证原生导入、COM 导入与动态调用的进程内插件给出提示
    /// </summary>
    /// <param name="cancellationToken">取消令牌</param>
    [Test]
    public async Task PackAsync_InProcessNativeAndDynamic_Warns(CancellationToken cancellationToken)
    {
        var stage = Path.Combine(_work, "stage");
        Directory.CreateDirectory(stage);
        await File.WriteAllTextAsync(Path.Combine(stage, "furion-plugin.json"), """
            {
              "id": "risk-demo",
              "name": "Risk Demo",
              "version": "1.0.0",
              "entry": "Furion.Code.risk-demo.dll"
            }
            """, cancellationToken);
        await File.WriteAllTextAsync(Path.Combine(stage, "Plugin.cs"), """
            using System.Runtime.InteropServices;
            using System.Threading;
            using System.Threading.Tasks;

            [ComImport]
            [Guid("00000000-0000-0000-0000-000000000001")]
            public interface IRiskCom;

            public sealed class RiskPlugin : IFurionPlugin
            {
                [DllImport("kernel32.dll")]
                public static extern int GetCurrentProcessId();

                public static void UseDynamic(dynamic value) => _ = value.ToString();

                public Task StartAsync(IFurionPluginContext context, CancellationToken cancellationToken = default)
                {
                    dynamic value = GetCurrentProcessId();
                    _ = value;
                    return Task.CompletedTask;
                }

                public Task StopAsync(IFurionPluginContext context, CancellationToken cancellationToken = default) => Task.CompletedTask;
            }
            """, cancellationToken);
        _ = FurionTestPluginCompiler.Compile(stage, "risk-demo", ["*.cs"]);

        var result = await new FurionPacker().PackAsync(new FurionPackOptions
        {
            SourceDirectory = stage,
            OutputPath = Path.Combine(_work, "risk-demo.fpkg")
        }, cancellationToken);

        await Assert.That(result.Warnings).IsNotNull();
        await Assert.That(result.Warnings).Contains(static warning => warning.Contains("native import", StringComparison.Ordinal));
        await Assert.That(result.Warnings).Contains(static warning => warning.Contains("COM import type", StringComparison.Ordinal));
        await Assert.That(result.Warnings.Any(static warning => warning.Contains("dynamic language runtime", StringComparison.Ordinal))).IsTrue();
    }
}
