// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Tests;

/// <summary>
/// 进程型插件运行时启动钩子的契约测试
/// </summary>
/// <remarks>
/// <c>DOTNET_STARTUP_HOOKS</c> 只认全局命名空间下的类型。
/// 入口必须是 <c>StartupHook.Initialize</c> 公开静态无参方法。
/// 类型名或命名空间变化会让钩子被运行时静默跳过。
/// </remarks>
public sealed class StartupHookTests
{
    /// <summary>
    /// 验证启动钩子保持全局内部类型与公开静态无参入口
    /// </summary>
    [Test]
    public async Task StartupHook_IsGlobalTypeWithStaticInitialize()
    {
        var type = Type.GetType("StartupHook, Furion", throwOnError: false);

        await Assert.That(type).IsNotNull();
        await Assert.That(type.IsNotPublic).IsTrue().Because("StartupHook must stay internal.");
        await Assert.That(type.Namespace).IsNull();
        await Assert.That(type.IsAbstract && type.IsSealed).IsTrue().Because("StartupHook must stay a static class.");
        var initialize = type.GetMethod("Initialize", BindingFlags.Public | BindingFlags.Static, Type.EmptyTypes);
        await Assert.That(initialize).IsNotNull();
        await Assert.That(initialize.ReturnType).IsEqualTo(typeof(void));
    }
}
