// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Runtime.CompilerServices;

namespace Furion.Tests;

/// <summary>
/// 测试进程环境
/// </summary>
/// <remarks>
/// 测试宿主的临时内容根在用例结束时会被删除。
/// 宿主配置若开着 reload 监视，目录消失后监听回调会重新注册监视并在后台任务里抛异常，没人观察就成了未观察任务异常。
/// 测试不需要磁盘配置的热重载，进程启动前统一关掉。
/// </remarks>
internal static class TestProcessEnvironment
{
    /// <summary>
    /// 关闭宿主配置的 reload 监视
    /// </summary>
    [ModuleInitializer]
    internal static void DisableHostConfigReload() =>
        Environment.SetEnvironmentVariable("DOTNET_hostBuilder:reloadConfigOnChange", "false");
}
