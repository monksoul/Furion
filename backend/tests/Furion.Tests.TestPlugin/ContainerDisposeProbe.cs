// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.TestPlugin;

/// <summary>
/// 记录插件容器释放时刻的探针
/// </summary>
/// <remarks>
/// 由插件容器持有为单例，容器释放时向插件目录的 <c>sequence-marker.txt</c> 追加 container 段。
/// </remarks>
public sealed class ContainerDisposeProbe : IDisposable
{
    /// <inheritdoc />
    public void Dispose()
    {
        var directory = Path.GetDirectoryName(typeof(ContainerDisposeProbe).Assembly.Location)!;
        File.AppendAllText(Path.Combine(directory, "sequence-marker.txt"), "container;");
    }
}
