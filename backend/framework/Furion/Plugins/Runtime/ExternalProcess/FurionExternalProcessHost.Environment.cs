// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.ExternalProcess;
using Furion.Plugins.Registry;
using Furion.Plugins.Storage;
using System.Collections;
using System.Globalization;

namespace Furion.Plugins.Runtime.ExternalProcess;

/// <summary>
/// 外部进程宿主的环境变量与启动信息
/// </summary>
internal sealed partial class FurionExternalProcessHost
{
    /// <summary>
    /// 宿主保留、清单不得覆盖的环境变量名
    /// </summary>
    /// <remarks>
    /// 清单设置的同名变量被跳过，始终用宿主值。
    /// </remarks>
    private static readonly FrozenSet<string> s_reservedEnvironmentVariables = FrozenSet.ToFrozenSet(
    [
        FurionDefaults.PluginChannelTokenVariable,
        FurionDefaults.PluginChannelTokenHeaderVariable,
        FurionDefaults.PluginChannelChallengeHeaderVariable,
        FurionDefaults.PluginChannelChallengeResponseHeaderVariable,
        "FURION_PLUGIN_ID",
        "FURION_PLUGIN_DIR",
        "FURION_PLUGIN_DATA_DIR"
    ], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 清单禁止设置的原生加载器与启动钩子变量
    /// </summary>
    /// <remarks>
    /// 清单设置其中任意变量时直接报错拒绝。
    /// </remarks>
    private static readonly FrozenSet<string> s_forbiddenManifestEnvironmentVariables = FrozenSet.ToFrozenSet(
    [
        "LD_PRELOAD",
        "LD_AUDIT",
        "LD_LIBRARY_PATH",
        "DYLD_INSERT_LIBRARIES",
        "DYLD_FRAMEWORK_PATH",
        "DYLD_LIBRARY_PATH",
        "DYLD_FORCE_FLAT_NAMESPACE",
        "DOTNET_STARTUP_HOOKS",
        "DOTNET_ADDITIONAL_DEPS",
        "DOTNET_HOST_PATH",
        "DOTNET_ROOT",
        "DOTNET_ROOT_X64",
        "DOTNET_ROOT_X86",
        "DOTNET_ROOT_ARM",
        "DOTNET_ROOT_ARM64",
        "DOTNET_ROOT(x86)",
        "DOTNET_DiagnosticPorts",
        "CORECLR_ENABLE_PROFILING",
        "CORECLR_PROFILER",
        "CORECLR_PROFILER_PATH",
        "ASPNETCORE_HOSTINGSTARTUPASSEMBLIES",
        "NODE_OPTIONS",
        "NODE_PATH",
        "PATH",
        "PATHEXT",
        "PYTHONPATH",
        "PYTHONHOME",
        "PERL5LIB",
        "PERL5OPT",
        "RUBYLIB",
        "RUBYOPT",
        "GEM_HOME",
        "GEM_PATH",
        "JAVA_TOOL_OPTIONS",
        "JDK_JAVA_OPTIONS"
    ], StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// 判断清单声明的环境变量是否被禁止
    /// </summary>
    /// <param name="name">环境变量名</param>
    /// <returns>被禁止时为真</returns>
    private static bool IsForbiddenManifestEnvironmentVariable(string name) =>
        s_forbiddenManifestEnvironmentVariables.Contains(name) ||
        name.StartsWith("TESTINGPLATFORM_", StringComparison.OrdinalIgnoreCase) ||
        name.StartsWith("MICROSOFT_TESTINGPLATFORM", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// 判断环境变量是否允许继承
    /// </summary>
    /// <param name="name">变量名</param>
    /// <returns>允许继承时为真</returns>
    private static bool IsInheritableVariable(string name) =>
        s_inheritableEnvironmentVariables.Contains(name, StringComparer.OrdinalIgnoreCase) &&
        !IsInstrumentationVariable(name);

    /// <summary>
    /// 构建子进程环境变量
    /// </summary>
    /// <param name="process">进程声明</param>
    /// <param name="record">插件记录</param>
    /// <param name="ports">已分配端口表</param>
    /// <param name="channelToken">宿主到子进程的通道令牌</param>
    /// <returns>合并后的环境变量</returns>
    /// <exception cref="FurionPluginOperationException">清单设置了禁止的环境变量时抛出</exception>
    private Dictionary<string, string> BuildEnvironment(FurionPluginProcess process, FurionPluginRecord record,
        Dictionary<string, int> ports, string channelToken)
    {
        var childEnvironment = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (DictionaryEntry pair in Environment.GetEnvironmentVariables())
        {
            if (pair is { Key: string key, Value: string value } && IsInheritableVariable(key))
            {
                childEnvironment[key] = value;
            }
        }

        EnsureDotnetRoot(childEnvironment);

        var dataDirectory =
            Path.Combine(environment.ContentRootPath, options.PluginHost.DataDirectory, record.PluginId);
        Directory.CreateDirectory(dataDirectory);
        childEnvironment["FURION_PLUGIN_ID"] = record.PluginId;
        childEnvironment["FURION_PLUGIN_DIR"] = record.InstallPath;
        childEnvironment["FURION_PLUGIN_DATA_DIR"] = dataDirectory;
        childEnvironment[FurionDefaults.PluginChannelTokenVariable] = channelToken;
        childEnvironment[FurionDefaults.PluginChannelTokenHeaderVariable] = FurionDefaults.PluginChannelTokenHeader;
        childEnvironment[FurionDefaults.PluginChannelChallengeHeaderVariable] =
            FurionDefaults.PluginChannelChallengeHeader;
        childEnvironment[FurionDefaults.PluginChannelChallengeResponseHeaderVariable] =
            FurionDefaults.PluginChannelChallengeResponseHeader;
        foreach (var port in ports)
        {
            childEnvironment[port.Key] = port.Value.ToString(CultureInfo.InvariantCulture);
        }

        if (process.EnvironmentVariables is not null)
        {
            foreach (var pair in process.EnvironmentVariables)
            {
                if (IsForbiddenManifestEnvironmentVariable(pair.Key))
                {
                    throw FurionPluginOperationException.ProcessEnvironmentForbidden(record.PluginId, pair.Key);
                }

                if (s_reservedEnvironmentVariables.Contains(pair.Key) || ports.ContainsKey(pair.Key))
                {
                    continue;
                }

                var value = pair.Value;
                foreach (var port in ports)
                {
                    value = value.Replace("{" + port.Key + "}", port.Value.ToString(CultureInfo.InvariantCulture),
                        StringComparison.Ordinal);
                }

                childEnvironment[pair.Key] = value;
            }
        }

        return childEnvironment;
    }

    /// <summary>
    /// 判断是否为插桩环境变量
    /// </summary>
    /// <param name="key">变量名</param>
    /// <returns>是否为插桩变量</returns>
    private static bool IsInstrumentationVariable(string key) =>
        key.Equals("DOTNET_STARTUP_HOOKS", StringComparison.Ordinal) ||
        key.Equals("CORECLR_ENABLE_PROFILING", StringComparison.Ordinal) ||
        key.Equals("CORECLR_PROFILER", StringComparison.Ordinal) ||
        key.Equals("CORECLR_PROFILER_PATH", StringComparison.Ordinal) ||
        key.StartsWith("TESTINGPLATFORM_", StringComparison.Ordinal) ||
        key.StartsWith("MICROSOFT_TESTINGPLATFORM", StringComparison.Ordinal);

    /// <summary>
    /// 补齐 .NET 运行时根目录环境变量
    /// </summary>
    /// <remarks>
    /// 两个根目录变量缺一个时按同值补齐，都缺时按大脑运行时目录补齐。
    /// 已设置的值不覆盖。
    /// </remarks>
    /// <param name="childEnvironment">待传入子进程的环境变量表</param>
    internal static void EnsureDotnetRoot(IDictionary<string, string> childEnvironment)
    {
        var architectureVariable = RuntimeInformation.ProcessArchitecture switch
        {
            Architecture.X86 => "DOTNET_ROOT_X86",
            Architecture.Arm => "DOTNET_ROOT_ARM",
            Architecture.Arm64 => "DOTNET_ROOT_ARM64",
            _ => "DOTNET_ROOT_X64"
        };
        if (childEnvironment.TryGetValue("DOTNET_ROOT", out var genericRoot))
        {
            childEnvironment.TryAdd(architectureVariable, genericRoot);
            return;
        }

        if (childEnvironment.TryGetValue(architectureVariable, out var architectureRoot))
        {
            childEnvironment.TryAdd("DOTNET_ROOT", architectureRoot);
            return;
        }

        var runtimeDirectory = Path.GetDirectoryName(typeof(object).Assembly.Location);
        if (string.IsNullOrEmpty(runtimeDirectory))
        {
            return;
        }

        var root = Path.GetFullPath(Path.Combine(runtimeDirectory, "..", "..", ".."));
        if (!Directory.Exists(Path.Combine(root, "shared", "Microsoft.NETCore.App")))
        {
            return;
        }

        childEnvironment.TryAdd("DOTNET_ROOT", root);
        childEnvironment.TryAdd(architectureVariable, root);
    }

    /// <summary>
    /// 构建子进程启动参数
    /// </summary>
    /// <remarks>
    /// 子进程只拿到白名单继承值、清单声明值和宿主注入的变量。
    /// 宿主环境里的凭据与插桩变量不会被继承。
    /// </remarks>
    /// <param name="record">插件记录</param>
    /// <param name="process">进程声明</param>
    /// <param name="childEnvironment">已合并的环境变量</param>
    /// <returns>可直接启动的进程参数</returns>
    /// <exception cref="FurionPluginOperationException">命令不可执行、路径逃逸或守卫资源缺失时抛出</exception>
    private ProcessStartInfo CreateStartInfo(FurionPluginRecord record, FurionPluginProcess process,
        Dictionary<string, string> childEnvironment)
    {
        var executable = ResolveExecutable(record.PluginId, record.InstallPath, process.Command[0]);
        var startInfo = new ProcessStartInfo
        {
            FileName = executable,
            WorkingDirectory =
                process.WorkingDirectory is null
                    ? record.InstallPath
                    : RequireInside(record.PluginId, record.InstallPath, process.WorkingDirectory),
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true
        };
        startInfo.InheritedHandles = [];

        if (OperatingSystem.IsWindows() || OperatingSystem.IsLinux() || OperatingSystem.IsAndroid())
        {
            startInfo.KillOnParentExit = true;
        }

        startInfo.Environment.Clear();
        var nodeGuardPath = PrepareNodeGuard(record, process);
        if (nodeGuardPath is not null)
        {
            startInfo.ArgumentList.Add("--require");
            startInfo.ArgumentList.Add(nodeGuardPath);
        }

        foreach (var argument in process.Command.Skip(1).Concat(process.Arguments))
        {
            startInfo.ArgumentList.Add(argument);
        }

        foreach (var pair in childEnvironment)
        {
            startInfo.Environment[pair.Key] = pair.Value;
        }

        return startInfo;
    }

    /// <summary>
    /// 为 Node 进程准备父进程死亡守卫
    /// </summary>
    /// <remarks>
    /// 守卫文件由宿主写入插件数据目录，不来自插件包。
    /// Windows 不注入，宿主退出时子进程随整树终止。
    /// </remarks>
    /// <param name="record">插件记录</param>
    /// <param name="process">进程声明</param>
    /// <returns>守卫文件绝对路径，不需要注入时为空</returns>
    /// <exception cref="FurionPluginOperationException">父进程死亡守卫资源缺失时抛出</exception>
    private string? PrepareNodeGuard(FurionPluginRecord record, FurionPluginProcess process)
    {
        if (OperatingSystem.IsWindows() || !FurionPluginPaths.IsNodeRuntimeHostCommand(process.Command[0]))
        {
            return null;
        }

        var dataDirectory =
            Path.Combine(environment.ContentRootPath, options.PluginHost.DataDirectory, record.PluginId);
        Directory.CreateDirectory(dataDirectory);
        var guardPath = Path.Combine(dataDirectory, ".furion-node-guard.cjs");
        using var resource = typeof(FurionExternalProcessHost).Assembly.GetManifestResourceStream(
                                 "Furion.Plugins.Runtime.ExternalProcess.Node.furion-parent-death-guard.cjs")
                             ?? throw FurionPluginOperationException.ProcessStartFailed(record.PluginId,
                                 "the Node parent-death guard resource is missing.");
        using var reader = new StreamReader(resource);
        File.WriteAllText(guardPath, reader.ReadToEnd(), new UTF8Encoding(false));
        return guardPath;
    }

    /// <summary>
    /// 解析可执行文件路径
    /// </summary>
    /// <remarks>
    /// 只放行 dotnet、node、nodejs 与安装目录内路径，其余拒绝。
    /// </remarks>
    /// <param name="pluginId">插件标识</param>
    /// <param name="installPath">安装目录</param>
    /// <param name="command">清单命令首项</param>
    /// <returns>可执行文件路径或命令名</returns>
    /// <exception cref="FurionPluginOperationException">命令不可执行或路径逃逸安装目录时抛出</exception>
    private static string ResolveExecutable(string pluginId, string installPath, string command)
    {
        if (FurionPluginPaths.IsRuntimeHostCommand(command))
        {
            return command;
        }

        return !FurionPluginPaths.IsSafeCommandPath(command)
            ? throw FurionPluginOperationException.ProcessStartFailed(pluginId,
                $"the command '{command}' is neither a path inside the plugin package nor a supported runtime host.")
            : RequireInside(pluginId, installPath, command);
    }

    /// <summary>
    /// 校验相对路径落在安装目录内
    /// </summary>
    /// <param name="pluginId">插件标识</param>
    /// <param name="installPath">安装目录</param>
    /// <param name="relative">相对路径</param>
    /// <returns>规范化后的绝对路径</returns>
    /// <exception cref="FurionPluginOperationException">路径逃逸安装目录时抛出</exception>
    private static string RequireInside(string pluginId, string installPath, string relative)
    {
        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(installPath));
        var resolved = Path.TrimEndingDirectorySeparator(Path.GetFullPath(Path.Combine(root, relative)));
        if (!FurionPluginPaths.IsWithin(root, resolved))
        {
            throw FurionPluginOperationException.ProcessStartFailed(pluginId,
                $"the declared path '{relative}' escapes the plugin install directory.");
        }

        return resolved;
    }
}
