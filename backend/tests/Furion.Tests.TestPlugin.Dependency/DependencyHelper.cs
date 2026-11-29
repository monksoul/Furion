// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.TestPlugin.Dependency;

/// <summary>
/// 测试插件依赖的独立程序集
/// </summary>
/// <remarks>
/// 插件把它作为非共享依赖从安装目录加载。
/// 可收集装载上下文指加载插件后还能整个卸载的加载方式。
/// 卸载插件时这个依赖随上下文一起释放。
/// </remarks>
public static class DependencyHelper
{
    /// <summary>
    /// 返回依赖程序集里的固定问候语
    /// </summary>
    /// <returns>固定问候语 hello-from-dependency</returns>
    public static string Greet() => "hello-from-dependency";
}
