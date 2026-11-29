// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Runtime.ExternalProcess;

/// <summary>
/// 进程型插件子进程的运行时启动钩子
/// </summary>
/// <remarks>
/// 类型名与入口签名由运行时约定，不能修改。
/// </remarks>
internal static class StartupHook
{
    /// <summary>
    /// 运行时在子进程启动早期调用
    /// </summary>
    public static void Initialize() => FurionUnixProcessLifetime.InitializeChildProcess();
}
