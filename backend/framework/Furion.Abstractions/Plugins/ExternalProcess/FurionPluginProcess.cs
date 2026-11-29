// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.Json.Serialization;

namespace Furion.Plugins.ExternalProcess;

/// <summary>
/// 进程型插件启动声明
/// </summary>
/// <remarks>
/// 对应清单文件 <c>furion-plugin.json</c> 里的 <c>process</c> 节。
/// 段内出现未声明字段即解析失败，不做静默忽略。
/// </remarks>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed class FurionPluginProcess
{
    /// <summary>
    /// 启动命令
    /// </summary>
    /// <remarks>
    /// 默认空列表。
    /// 逐项传给进程，不拼成一条命令，不经过 shell。
    /// 首项只接受 <c>dotnet</c>、<c>node</c>、<c>nodejs</c> 或包内相对路径。
    /// </remarks>
    [JsonPropertyName("command")]
    public IReadOnlyList<string> Command { get; init; } = [];

    /// <summary>
    /// 追加参数
    /// </summary>
    /// <remarks>
    /// 默认空列表，逐项接在启动命令之后传递，不做拼接。
    /// </remarks>
    [JsonPropertyName("args")]
    public IReadOnlyList<string> Arguments { get; init; } = [];

    /// <summary>
    /// 是否保留完整公开路径
    /// </summary>
    /// <remarks>
    /// 只对挂载位置为插件自有前缀的进程插件有效。
    /// 为真时转发完整请求路径，不剥插件前缀。
    /// 默认假，转发前剥掉插件路由前缀。
    /// </remarks>
    [JsonPropertyName("preservePath")]
    public bool PreservePath { get; init; }

    /// <summary>
    /// 工作目录
    /// </summary>
    /// <remarks>
    /// 必须是包内的相对路径，为空时用包根。
    /// </remarks>
    [JsonPropertyName("workingDirectory")]
    public string? WorkingDirectory { get; init; }

    /// <summary>
    /// 环境变量
    /// </summary>
    /// <remarks>
    /// 只继承启动与定位运行时必需的宿主环境变量，同名时清单值优先。
    /// 宿主保留的变量名与端口名恒以宿主值为准。
    /// 值里的端口占位符会换成实际端口，如 <c>{MAIN_PORT}</c>。
    /// </remarks>
    [JsonPropertyName("env")]
    public IReadOnlyDictionary<string, string>? EnvironmentVariables { get; init; }

    /// <summary>
    /// 等待健康就绪的上限秒数
    /// </summary>
    /// <remarks>
    /// 默认 30 秒，受宿主插件启动限时限制。
    /// 超时未就绪时终止整棵进程树，插件标记为失败。
    /// 错误码为 <c>plugin.process_unhealthy</c>。
    /// </remarks>
    [JsonPropertyName("startupTimeoutSeconds")]
    public int StartupTimeoutSeconds { get; init; } = 30;

    /// <summary>
    /// 等待优雅停止的上限秒数
    /// </summary>
    /// <remarks>
    /// 默认 10 秒，受宿主插件停止限时限制。
    /// 优雅停止最多等声明的秒数，超时终止整棵进程树。
    /// </remarks>
    [JsonPropertyName("shutdownTimeoutSeconds")]
    public int ShutdownTimeoutSeconds { get; init; } = 10;

    /// <summary>
    /// 健康探针
    /// </summary>
    /// <remarks>
    /// 为空表示未声明健康探针。
    /// </remarks>
    [JsonPropertyName("health")]
    public FurionPluginProcessHealth? Health { get; init; }

    /// <summary>
    /// 停止钩子
    /// </summary>
    /// <remarks>
    /// 为空表示未声明停止钩子。
    /// </remarks>
    [JsonPropertyName("shutdown")]
    public FurionPluginProcessShutdown? Shutdown { get; init; }

    /// <summary>
    /// 端口声明
    /// </summary>
    /// <remarks>
    /// 默认空列表。
    /// 宿主按名分配回环随机端口，再把实际端口写入同名环境变量。
    /// 未声明任何端口时自动提供 <c>MAIN_PORT</c>。
    /// </remarks>
    [JsonPropertyName("ports")]
    public IReadOnlyList<FurionPluginProcessPort> Ports { get; init; } = [];

    /// <summary>
    /// 事件订阅清单
    /// </summary>
    /// <remarks>
    /// 默认空列表，即不订阅事件。
    /// 每项是事件类型的简单名或带命名空间全名，区分大小写，<c>"*"</c> 表示全部事件。
    /// 非空时推送到进程的 <c>/furion-events</c> 端点，同一条至多投递一次。
    /// </remarks>
    [JsonPropertyName("events")]
    public IReadOnlyList<string> Events { get; init; } = [];

    /// <summary>
    /// 标准输出或标准错误各自的字节上限
    /// </summary>
    /// <remarks>
    /// 默认 1048576 即 1 MiB。
    /// 超出上限后不再转发，只记一次警告。
    /// </remarks>
    [JsonPropertyName("outputBytesLimit")]
    public int OutputBytesLimit { get; init; } = 1024 * 1024;
}
