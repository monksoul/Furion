// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Globalization;
using System.Reflection.Emit;

namespace Furion.Tests;

/// <summary>
/// 统计两期回调调用次数的模块基类
/// </summary>
/// <remarks>
/// 抽象类型被模块发现跳过，只作为动态生成模块的基类使用。
/// 子类继承两个回调即可，调用次数由本基类累计。
/// </remarks>
public abstract class CountingModule : IFurionModule
{
    /// <summary>
    /// 记录构建期调用
    /// </summary>
    /// <param name="context">模块构建期上下文</param>
    public virtual void ConfigureBuilder(FurionModuleBuilderContext context) => ModuleInvocationCounter.CountBuilder();

    /// <summary>
    /// 记录应用期调用
    /// </summary>
    /// <param name="context">模块应用期上下文</param>
    public virtual void ConfigureApp(FurionModuleAppContext context) => ModuleInvocationCounter.CountApp();
}

/// <summary>
/// 记录模块构建期与应用期的调用次数
/// </summary>
/// <remarks>
/// 计数保存在进程内静态字段，多个用例会互相影响。
/// 断言前必须调用 <see cref="Reset" />，否则读到上一次的计数。
/// </remarks>
public static class ModuleInvocationCounter
{
    /// <summary>
    /// 构建期调用数
    /// </summary>
    private static int s_builderCalls;

    /// <summary>
    /// 应用期调用数
    /// </summary>
    private static int s_appCalls;

    /// <summary>
    /// 构建期调用数
    /// </summary>
    public static int BuilderCalls => s_builderCalls;

    /// <summary>
    /// 应用期调用数
    /// </summary>
    public static int AppCalls => s_appCalls;

    /// <summary>
    /// 计数构建期调用
    /// </summary>
    public static void CountBuilder() => s_builderCalls++;

    /// <summary>
    /// 计数应用期调用
    /// </summary>
    public static void CountApp() => s_appCalls++;

    /// <summary>
    /// 复位计数
    /// </summary>
    public static void Reset()
    {
        s_builderCalls = 0;
        s_appCalls = 0;
    }
}

/// <summary>
/// 构建期注册一条标记服务的模块基类
/// </summary>
/// <remarks>
/// 动态生成的模块继承本基类，批量模块场景下每个模块各注册一条服务。
/// </remarks>
public abstract class RegisteringModule : IFurionModule
{
    /// <summary>
    /// 构建期注册一条标记服务
    /// </summary>
    /// <param name="context">模块构建期上下文</param>
    public void ConfigureBuilder(FurionModuleBuilderContext context) => context.Services.AddSingleton<EmittedModuleMarker>();
}

/// <summary>
/// 动态模块注册的标记服务
/// </summary>
public sealed class EmittedModuleMarker;

/// <summary>
/// 在运行时批量生成模块类型的测试工具
/// </summary>
/// <remarks>
/// 在可回收动态程序集里批量派生模块基类。
/// 程序集可回收，测试结束不必手动卸载。
/// 供验证模块批量装配顺序与调用计数的用例使用。
/// </remarks>
internal static class ModuleEmitter
{
    /// <summary>
    /// 生成指定数量的模块类型
    /// </summary>
    /// <param name="assemblyName">动态程序集名</param>
    /// <param name="count">模块类型数量</param>
    /// <returns>动态程序集</returns>
    public static Assembly Emit(string assemblyName, int count) => Emit(assemblyName, count, typeof(CountingModule));

    /// <summary>
    /// 生成指定数量的模块类型
    /// </summary>
    /// <param name="assemblyName">动态程序集名</param>
    /// <param name="count">模块类型数量</param>
    /// <param name="baseType">模块类型的基类</param>
    /// <returns>动态程序集</returns>
    /// <exception cref="ArgumentNullException">基类为空时抛出</exception>
    public static Assembly Emit(string assemblyName, int count, Type baseType)
    {
        ArgumentNullException.ThrowIfNull(baseType);
        var builder = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(assemblyName), AssemblyBuilderAccess.RunAndCollect);
        var module = builder.DefineDynamicModule("modules");
        for (var index = 0; index < count; index++)
        {
            var type = module.DefineType("EmittedModule" + index.ToString("D6", CultureInfo.InvariantCulture), TypeAttributes.Public | TypeAttributes.Class | TypeAttributes.Sealed, baseType);
            type.CreateType();
        }

        return builder;
    }

    /// <summary>
    /// 生成模块描述符清单
    /// </summary>
    /// <param name="assembly">动态程序集</param>
    /// <returns>模块描述符清单</returns>
    public static IReadOnlyList<FurionModuleDescriptor> Describe(Assembly assembly) =>
        [.. assembly.GetTypes().Where(static type => typeof(IFurionModule).IsAssignableFrom(type)).Select(static type => new FurionModuleDescriptor(type, null, FurionModuleSource.Host, null))];
}
