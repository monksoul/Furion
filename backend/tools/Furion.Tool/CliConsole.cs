// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text.Json;

namespace Furion.Tool;

/// <summary>
/// 输出冗余级别
/// </summary>
internal enum CliVerbosity
{
    /// <summary>
    /// 只输出错误与最终结果
    /// </summary>
    Quiet = 0,

    /// <summary>
    /// 结果加过程信息
    /// </summary>
    Normal = 1
}

/// <summary>
/// 命令行全局输出选项
/// </summary>
/// <param name="Json">是否输出机器可读 JSON 对象</param>
/// <param name="Verbosity">输出冗余级别</param>
/// <param name="UseColor">是否在人类输出上使用 ANSI 颜色</param>
internal sealed record CliGlobals(bool Json, CliVerbosity Verbosity, bool UseColor)
{
    /// <summary>
    /// 默认全局选项
    /// </summary>
    public static readonly CliGlobals Default = new(false, CliVerbosity.Normal, true);
}

/// <summary>
/// 全局输出选项与取消令牌的进程内载体
/// </summary>
internal static class CliAmbient
{
    /// <summary>
    /// 全局输出选项的异步上下文槽
    /// </summary>
    private static readonly AsyncLocal<CliGlobals?> s_globals = new();

    /// <summary>
    /// 取消令牌的异步上下文槽
    /// </summary>
    private static readonly AsyncLocal<CancellationToken?> s_cancellation = new();

    /// <summary>
    /// 全局输出选项，只在主入口设置一次
    /// </summary>
    /// <remarks>
    /// 按异步上下文隔离，并行调用互不影响。
    /// 未设置时取 <see cref="CliGlobals.Default" />。
    /// </remarks>
    public static CliGlobals Globals
    {
        get => s_globals.Value ?? CliGlobals.Default;
        set => s_globals.Value = value;
    }

    /// <summary>
    /// 当前命令的取消令牌
    /// </summary>
    /// <remarks>
    /// 按异步上下文隔离，并行调用互不影响。
    /// </remarks>
    public static CancellationToken CancellationToken
    {
        get => s_cancellation.Value ?? CancellationToken.None;
        set => s_cancellation.Value = value;
    }
}

/// <summary>
/// 命令行错误报告
/// </summary>
/// <param name="Code">稳定英文错误族标识，供机器判定</param>
/// <param name="Message">失败原因</param>
/// <param name="Remediation">修复建议，为空时人类输出不打印</param>
/// <param name="RemediationCommand">修复命令建议，默认空</param>
/// <param name="RemediationSnippet">修复片段建议，默认空</param>
/// <param name="Detail">宿主返回的稳定英文原因，默认空</param>
/// <param name="TraceId">宿主返回的追踪标识，默认空</param>
/// <param name="State">宿主返回的状态片段，默认空</param>
/// <param name="Details">宿主返回的扩展细节，默认空</param>
internal sealed record CliFailure(string Code, string Message, string? Remediation,
    string? RemediationCommand = null, string? RemediationSnippet = null,
    string? Detail = null, string? TraceId = null, string? State = null, JsonElement? Details = null);

/// <summary>
/// 人类可读和机器可读输出的出口
/// </summary>
internal static class CliOutput
{
    /// <summary>
    /// 机器可读 JSON 输出选项
    /// </summary>
    /// <remarks>
    /// 固定 camelCase。
    /// </remarks>
    internal static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    /// <summary>
    /// 从参数表剥离全局选项，返回剩余参数
    /// </summary>
    /// <remarks>
    /// 双横线之后的参数不再当作全局选项。
    /// </remarks>
    /// <param name="args">命令行参数</param>
    /// <param name="globals">解析出的全局选项</param>
    /// <param name="error">全局选项错误，合法时为空</param>
    /// <returns>剩余参数，全局选项非法时为空数组</returns>
    public static string[] SplitGlobals(string[] args, out CliGlobals globals, out string? error)
    {
        var json = false;
        var verbosity = CliVerbosity.Normal;
        var remaining = new List<string>(args.Length);
        var literal = false;
        error = null;

        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];
            if (literal)
            {
                remaining.Add(argument);
                continue;
            }

            if (argument == "--")
            {
                literal = true;
                continue;
            }

            switch (argument)
            {
                case "--json":
                    json = true;
                    break;
                case "--verbosity":
                    if (index + 1 >= args.Length || args[index + 1].StartsWith('-'))
                    {
                        error = "The --verbosity option requires a value: quiet or normal.";
                        break;
                    }

                    if (!TryParseVerbosity(args[index + 1], out verbosity))
                    {
                        error = $"Invalid --verbosity value '{args[index + 1]}'. Expected quiet or normal.";
                        break;
                    }

                    index++;
                    break;
                default:
                    remaining.Add(argument);
                    break;
            }

            if (error is not null)
            {
                break;
            }
        }

        var useColor = !Console.IsOutputRedirected
            && !Console.IsErrorRedirected
            && string.IsNullOrEmpty(Environment.GetEnvironmentVariable("NO_COLOR"));
        globals = new CliGlobals(json, verbosity, useColor);
        return error is null ? [.. remaining] : [];
    }

    /// <summary>
    /// 解析冗余级别名
    /// </summary>
    /// <param name="text">级别名，<c>quiet</c> 或 <c>normal</c></param>
    /// <param name="verbosity">解析出的级别，失败时为普通级别</param>
    /// <returns>解析成功返回真</returns>
    private static bool TryParseVerbosity(string text, out CliVerbosity verbosity)
    {
        switch (text.ToLowerInvariant())
        {
            case "quiet":
                verbosity = CliVerbosity.Quiet;
                return true;
            case "normal":
                verbosity = CliVerbosity.Normal;
                return true;
            default:
                verbosity = CliVerbosity.Normal;
                return false;
        }
    }

    /// <summary>
    /// 当前是否输出机器可读 JSON
    /// </summary>
    public static bool Json => CliAmbient.Globals.Json;

    /// <summary>
    /// 输出成功结果
    /// </summary>
    /// <remarks>
    /// 只在 JSON 形态写标准输出。
    /// 人类可读的成功信息由各子命令自行打印。
    /// </remarks>
    /// <param name="command">子命令名</param>
    /// <param name="data">机器可读结果数据</param>
    public static void WriteSuccess(string command, object? data)
    {
        if (CliAmbient.Globals.Json)
        {
            var payload = new { ok = true, command, data };
            Console.WriteLine(JsonSerializer.Serialize(payload, JsonOptions));
        }
    }

    /// <summary>
    /// 输出一行人类可读信息
    /// </summary>
    /// <remarks>
    /// JSON 形态下不输出，安静级别下不输出。
    /// </remarks>
    /// <param name="message">信息文本</param>
    public static void WriteHuman(string message)
    {
        if (CliAmbient.Globals.Json || CliAmbient.Globals.Verbosity < CliVerbosity.Normal)
        {
            return;
        }

        Console.WriteLine(message);
    }

    /// <summary>
    /// 输出最终结果行
    /// </summary>
    /// <remarks>
    /// JSON 形态下不输出，安静级别下仍然输出。
    /// </remarks>
    /// <param name="message">结果文本</param>
    public static void WriteResult(string message)
    {
        if (CliAmbient.Globals.Json)
        {
            return;
        }

        Console.WriteLine(message);
    }

    /// <summary>
    /// 输出警告
    /// </summary>
    /// <remarks>
    /// JSON 形态写结构化警告行，人类形态写一行文本。
    /// </remarks>
    /// <param name="code">稳定英文警告代码</param>
    /// <param name="message">警告文本</param>
    public static void WriteWarning(string code, string message)
    {
        if (CliAmbient.Globals.Json)
        {
            Console.Error.WriteLine(JsonSerializer.Serialize(new { warning = new { code, message } }, JsonOptions));
            return;
        }

        Console.Error.WriteLine($"warning [{code}]: {message}");
    }

    /// <summary>
    /// 输出失败结果，人类与机器两种形态
    /// </summary>
    /// <remarks>
    /// 两种形态都写标准错误。
    /// </remarks>
    /// <param name="command">子命令名</param>
    /// <param name="failure">失败报告</param>
    public static void WriteFailure(string command, CliFailure failure)
    {
        if (CliAmbient.Globals.Json)
        {
            var payload = new
            {
                ok = false,
                command,
                error = new
                {
                    failure.Code,
                    failure.Message,
                    failure.Remediation,
                    failure.RemediationCommand,
                    failure.RemediationSnippet,
                    failure.Detail,
                    failure.TraceId,
                    failure.State,
                    failure.Details
                }
            };
            Console.Error.WriteLine(JsonSerializer.Serialize(payload, JsonOptions));
            return;
        }

        var codeText = string.IsNullOrEmpty(failure.Code) ? string.Empty : $" [{failure.Code}]";
        var prefix = Colorize("error", "31");
        Console.Error.WriteLine($"{prefix}{codeText}: {failure.Message}");
        if (!string.IsNullOrWhiteSpace(failure.Remediation))
        {
            Console.Error.WriteLine($"how to fix: {failure.Remediation}");
        }

        if (!string.IsNullOrWhiteSpace(failure.RemediationCommand))
        {
            Console.Error.WriteLine($"run: {failure.RemediationCommand}");
        }

        if (!string.IsNullOrWhiteSpace(failure.RemediationSnippet))
        {
            Console.Error.WriteLine($"add: {failure.RemediationSnippet}");
        }
    }

    /// <summary>
    /// 按颜色开关包装 ANSI 颜色码
    /// </summary>
    /// <remarks>
    /// 输出被重定向或设置了 <c>NO_COLOR</c> 环境变量时不着色。
    /// </remarks>
    /// <param name="text">文本</param>
    /// <param name="code">ANSI 颜色码</param>
    /// <returns>带颜色码的文本，不着色时原样返回</returns>
    private static string Colorize(string text, string code) =>
        CliAmbient.Globals.UseColor ? $"\e[{code}m{text}\e[0m" : text;
}
