// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Runtime.CompilerServices;

namespace Furion.Tests;

/// <summary>
/// 测试进程环境
/// </summary>
/// <remarks>
/// 测试宿主的临时内容根在用例结束时删除。
/// 关闭宿主配置重载，否则删除后文件监听会在后台抛未观察异常。
/// </remarks>
internal static class TestProcessEnvironment
{
    /// <summary>
    /// 关闭宿主配置重载
    /// </summary>
    [ModuleInitializer]
    internal static void DisableHostConfigReload() =>
        Environment.SetEnvironmentVariable("DOTNET_hostBuilder:reloadConfigOnChange", "false");
}
