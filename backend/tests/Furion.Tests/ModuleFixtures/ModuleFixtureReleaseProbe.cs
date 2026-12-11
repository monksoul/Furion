// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Configuration;

namespace Furion.Tests.ModuleFixtures;

/// <summary>
/// 服务期失败释放测试的计数
/// </summary>
public static class ModuleFixtureReleaseProbe
{
    /// <summary>
    /// 已释放的模块实例数
    /// </summary>
    public static int DisposeCount { get; private set; }

    /// <summary>
    /// 记录一次释放
    /// </summary>
    public static void RecordDispose() => DisposeCount++;

    /// <summary>
    /// 清空计数
    /// </summary>
    public static void Reset() => DisposeCount = 0;
}

/// <summary>
/// 可释放的首个模块
/// </summary>
/// <remarks>
/// 构建期不做任何事，释放时把计数加一。
/// </remarks>
[FurionModule(After = [typeof(AlphaModule)])]
public sealed class DisposableFirstModule : IFurionModule, IDisposable
{
    /// <summary>
    /// 构建期不注册任何服务
    /// </summary>
    /// <param name="context">模块构建期上下文</param>
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
    }

    /// <inheritdoc />
    public void Dispose() => ModuleFixtureReleaseProbe.RecordDispose();
}

/// <summary>
/// 按配置键失败的后继模块
/// </summary>
/// <remarks>
/// <c>FailModule</c> 等于本类型名时构建期抛出异常。
/// </remarks>
[FurionModule(After = [typeof(DisposableFirstModule)])]
public sealed class FailingSecondModule : IFurionModule
{
    /// <summary>
    /// 按配置键触发构建期异常
    /// </summary>
    /// <param name="context">模块构建期上下文</param>
    /// <exception cref="InvalidOperationException"><c>FailModule</c> 配置为本类型名时抛出</exception>
    public void ConfigureBuilder(FurionModuleBuilderContext context)
    {
        if (context.Configuration.GetValue<string>(ModuleFixtureKeys.FailModule) == nameof(FailingSecondModule))
        {
            throw new InvalidOperationException("Second module failed.");
        }
    }
}
