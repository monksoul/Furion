// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Diagnose;

namespace Furion.Tool;

/// <summary>
/// 宿主管理面连接选项
/// </summary>
/// <remarks>
/// 令牌默认取 <c>FURION_TOKEN</c> 环境变量，命令行显式传入时只告警不拒绝。
/// 请求不隐式重试，是否重试由调用方按幂等策略决定。
/// </remarks>
internal sealed class CliConnectionOptions
{
    /// <summary>
    /// 管理面授权令牌的环境变量名
    /// </summary>
    public const string TokenEnvironmentVariable = "FURION_TOKEN";

    /// <summary>
    /// 命令行显式传令牌时的风险提示
    /// </summary>
    public const string TokenExposureWarning = "warning: --token exposes the bearer token in the process list and shell history; prefer the FURION_TOKEN environment variable.";

    /// <summary>
    /// 令牌经明文 HTTP 发往非回环主机时的风险提示
    /// </summary>
    public const string CleartextTokenWarning = "warning: the bearer token is sent over plaintext HTTP to a non-loopback host; use https or a loopback/tunnel endpoint.";

    /// <summary>
    /// 去掉末尾斜杠的管理面基地址，默认空
    /// </summary>
    public string? HttpBase { get; private set; }

    /// <summary>
    /// 管理面授权令牌，取不到时为空
    /// </summary>
    public string? Token { get; private set; }

    /// <summary>
    /// 令牌是否来自命令行
    /// </summary>
    public bool TokenFromCommandLine { get; private set; }

    /// <summary>
    /// HTTP 请求超时秒数，默认 10
    /// </summary>
    public int TimeoutSeconds { get; private set; } = 10;

    /// <summary>
    /// 创建从环境变量读取令牌的连接选项
    /// </summary>
    /// <returns>连接选项</returns>
    public static CliConnectionOptions Create()
    {
        return new CliConnectionOptions { Token = Environment.GetEnvironmentVariable(TokenEnvironmentVariable) };
    }

    /// <summary>
    /// 尝试解析一个连接选项
    /// </summary>
    /// <remarks>
    /// 不是连接选项时返回假，参数游标不动。
    /// 解析失败时返回真并给出错误文案，由命令映射成 <see cref="CliErrorCodes.Usage" />。
    /// 只有声明支持超时的子命令才接受 <c>--timeout</c>。
    /// </remarks>
    /// <param name="args">命令行参数</param>
    /// <param name="index">当前参数位置，读取到值后前移</param>
    /// <param name="options">连接选项，解析结果写入这个实例</param>
    /// <param name="allowTimeout">是否接受 <c>--timeout</c></param>
    /// <param name="error">解析失败原因，成功或不是连接选项时为空</param>
    /// <returns>参数是否属于连接选项</returns>
    public static bool TryParseOption(string[] args, ref int index, CliConnectionOptions options, bool allowTimeout, out string? error)
    {
        error = null;
        var argument = args[index];
        switch (argument)
        {
            case "--http":
                if (!TryReadValue(args, ref index, out var http))
                {
                    error = "Missing value for --http.";
                    return true;
                }

                if (!TryNormalizeHttpBase(http, out var normalizedHttp, out var httpError))
                {
                    error = httpError;
                    return true;
                }

                options.HttpBase = normalizedHttp;
                return true;
            case "--token":
                if (!TryReadValue(args, ref index, out var token))
                {
                    error = "Missing value for --token.";
                    return true;
                }

                options.Token = token;
                options.TokenFromCommandLine = true;
                return true;
            case "--timeout" when allowTimeout:
                if (!TryReadValue(args, ref index, out var timeoutText) || !int.TryParse(timeoutText, out var timeout) || timeout <= 0)
                {
                    error = "Missing or invalid value for --timeout; use a positive number of seconds.";
                    return true;
                }

                options.TimeoutSeconds = timeout;
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// 读取选项后紧跟的值
    /// </summary>
    /// <remarks>
    /// 没有下一个参数或以横线开头时按缺少值处理。
    /// </remarks>
    /// <param name="args">参数表</param>
    /// <param name="index">选项位置，读取后前移到值位置</param>
    /// <param name="value">读到的值，没有时为空字符串</param>
    /// <returns>是否有值可读</returns>
    public static bool TryReadValue(string[] args, ref int index, out string value)
    {
        if (index + 1 < args.Length && !args[index + 1].StartsWith('-'))
        {
            value = args[++index];
            return true;
        }

        value = string.Empty;
        return false;
    }

    /// <summary>
    /// 校验并规范化宿主管理面基址
    /// </summary>
    /// <remarks>
    /// 规范化去掉查询串与末尾斜杠，只保留协议、主机与路径。
    /// </remarks>
    /// <param name="value">用户传入的地址</param>
    /// <param name="normalized">规范化后的基址，校验失败时为空</param>
    /// <param name="error">校验失败原因，成功时为空</param>
    /// <returns>合法时返回真</returns>
    public static bool TryNormalizeHttpBase(string value, out string normalized, out string error)
    {
        normalized = string.Empty;
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps))
        {
            error = "The --http value must be an absolute http:// or https:// URL.";
            return false;
        }

        normalized = uri.GetLeftPart(UriPartial.Path).TrimEnd('/');
        error = string.Empty;
        return true;
    }

    /// <summary>
    /// 命令行显式传令牌时写风险提示
    /// </summary>
    /// <remarks>
    /// JSON 输出时不写，提示写标准错误。
    /// </remarks>
    public async Task WarnIfTokenFromCommandLineAsync()
    {
        if (CliAmbient.Globals.Json)
        {
            return;
        }

        if (TokenFromCommandLine)
        {
            await Console.Error.WriteLineAsync(TokenExposureWarning);
        }

        if (!string.IsNullOrEmpty(Token) && HttpBase is { Length: > 0 } baseUrl
            && Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttp
            && !uri.IsLoopback)
        {
            await Console.Error.WriteLineAsync(CleartextTokenWarning);
        }
    }

    /// <summary>
    /// 按连接选项创建管理面请求客户端
    /// </summary>
    /// <remarks>
    /// 返回的客户端由调用方释放。
    /// </remarks>
    /// <param name="clientTimeout">客户端级请求超时，默认空表示不限时</param>
    /// <returns>管理面请求客户端</returns>
    public ToolManagementClient CreateClient(TimeSpan? clientTimeout = null)
    {
        return new ToolManagementClient(HttpBase ?? string.Empty, Token, clientTimeout);
    }
}
