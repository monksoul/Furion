// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Logging;
using System.Text;
using System.Text.Json;

namespace Furion.Sandbox.Security;

/// <summary>
/// 管理操作审计的落盘存储
/// </summary>
/// <remarks>
/// 记录以 JSON 行追加到数据目录下的 <c>management-audit.jsonl</c>，文件权限收紧到仅当前账号访问。
/// 文件超过上限时只保留最近 2000 条。
/// 读取按新到旧，损坏行跳过，插件数据目录删除不影响审计。
/// </remarks>
public sealed class FurionSandboxAuditStore
{
    /// <summary>
    /// 审计文件名
    /// </summary>
    public const string FileName = "management-audit.jsonl";

    /// <summary>
    /// 成功结果
    /// </summary>
    public const string SucceededOutcome = "Succeeded";

    /// <summary>
    /// 拒绝结果
    /// </summary>
    public const string DeniedOutcome = "Denied";

    /// <summary>
    /// 失败结果
    /// </summary>
    public const string FaultedOutcome = "Faulted";

    /// <summary>
    /// 文件字节上限
    /// </summary>
    public const long MaxFileBytes = 4 * 1024 * 1024;

    /// <summary>
    /// 超限时保留的记录条数
    /// </summary>
    public const int RetainedEntries = 2000;

    /// <summary>
    /// 单次读取条数上限
    /// </summary>
    public const int MaxQueryEntries = 500;

    /// <summary>
    /// 序列化选项
    /// </summary>
    private static readonly JsonSerializerOptions s_jsonOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// 读写锁
    /// </summary>
    private readonly Lock _sync = new();

    /// <summary>
    /// 审计文件完整路径
    /// </summary>
    private readonly string _path;

    /// <summary>
    /// 日志记录器
    /// </summary>
    private readonly ILogger<FurionSandboxAuditStore>? _logger;

    /// <summary>
    /// 审计文件权限是否已收紧
    /// </summary>
    private bool _restricted;

    /// <summary>
    /// 初始化审计存储
    /// </summary>
    /// <param name="dataPath">审计文件所在目录</param>
    /// <param name="logger">日志记录器，默认空时不记录写入失败</param>
    /// <exception cref="ArgumentNullException">目录为 null 时抛出</exception>
    /// <exception cref="ArgumentException">目录为空或只含空白时抛出</exception>
    public FurionSandboxAuditStore(string dataPath, ILogger<FurionSandboxAuditStore>? logger = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataPath);
        _path = Path.Combine(dataPath, FileName);
        _logger = logger;
    }

    /// <summary>
    /// 追加一条审计记录
    /// </summary>
    /// <param name="entry">审计记录</param>
    /// <returns>写入成功返回真，审计文件不可写返回假</returns>
    /// <exception cref="ArgumentNullException">记录为空时抛出</exception>
    public bool Record(FurionSandboxAuditEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        lock (_sync)
        {
            try
            {
                var directory = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(directory))
                {
                    _ = Directory.CreateDirectory(directory);
                }

                EnsureRestrictedFile();
                File.AppendAllText(_path, JsonSerializer.Serialize(entry, s_jsonOptions) + Environment.NewLine, Encoding.UTF8);
                if (new FileInfo(_path).Length > MaxFileBytes)
                {
                    Trim();
                }

                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidOperationException)
            {
                _logger?.LogError(exception, "The sandbox management audit could not be written to {AuditPath}; the operation result must be treated as not audited.", _path);
                return false;
            }
        }
    }

    /// <summary>
    /// 保证审计文件存在且权限只允许当前账号
    /// </summary>
    /// <remarks>
    /// 先建空文件再收紧权限，记录内容不会落在宽权限下。
    /// 权限只在首次写入时收紧一次。
    /// </remarks>
    private void EnsureRestrictedFile()
    {
        if (_restricted)
        {
            return;
        }

        if (!File.Exists(_path))
        {
            using (File.Create(_path))
            {
            }
        }

        FurionSandboxOwnerOnlyAcl.Apply(_path);
        _restricted = true;
    }

    /// <summary>
    /// 读取最近的审计记录
    /// </summary>
    /// <remarks>
    /// 文件不存在或不可读时返回空列表。
    /// </remarks>
    /// <param name="limit">最多返回条数，默认 100，上限 500</param>
    /// <returns>审计记录</returns>
    public IReadOnlyList<FurionSandboxAuditEntry> Recent(int limit = 100)
        => TryRecent(limit, out var entries) ? entries : [];

    /// <summary>
    /// 清洗审计文本里的控制字符并限长
    /// </summary>
    /// <remarks>
    /// 客户端可控文本写入日志或审计前统一清洗。
    /// </remarks>
    /// <param name="value">原始文本</param>
    /// <returns>去掉控制字符并截断后的文本</returns>
    internal static string SanitizeText(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var builder = new StringBuilder(Math.Min(value.Length, 256));
        foreach (var character in value)
        {
            if (builder.Length == 256)
            {
                break;
            }

            if (!char.IsControl(character))
            {
                builder.Append(character);
            }
        }

        return builder.ToString();
    }

    /// <summary>
    /// 尝试读取最近的审计记录
    /// </summary>
    /// <remarks>
    /// 文件不存在返回空列表与真，文件存在但不可读返回假。
    /// </remarks>
    /// <param name="limit">最多返回条数，默认 100，上限 500</param>
    /// <param name="entries">读取到的审计记录，读不到时为空列表</param>
    /// <returns>读取成功返回真，文件不可读返回假</returns>
    public bool TryRecent(int limit, out IReadOnlyList<FurionSandboxAuditEntry> entries)
    {
        var take = Math.Clamp(limit, 1, MaxQueryEntries);
        entries = [];
        lock (_sync)
        {
            if (Directory.Exists(_path))
            {
                _logger?.LogError("The sandbox management audit path {AuditPath} is a directory, not a file.", _path);
                return false;
            }

            if (!File.Exists(_path))
            {
                return true;
            }

            string[] lines;
            try
            {
                lines = File.ReadAllLines(_path, Encoding.UTF8);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                _logger?.LogError(exception, "The sandbox management audit at {AuditPath} could not be read.", _path);
                return false;
            }

            var found = new List<FurionSandboxAuditEntry>(take);
            for (var index = lines.Length - 1; index >= 0 && found.Count < take; index--)
            {
                if (string.IsNullOrWhiteSpace(lines[index]))
                {
                    continue;
                }

                try
                {
                    if (JsonSerializer.Deserialize<FurionSandboxAuditEntry>(lines[index], s_jsonOptions) is { } entry)
                    {
                        found.Add(entry);
                    }
                }
                catch (JsonException)
                {
                    continue;
                }
            }

            entries = found;
            return true;
        }
    }

    /// <summary>
    /// 把文件收缩到最近一段记录
    /// </summary>
    /// <remarks>
    /// 先写临时文件再替换原文件，写入中途失败不会留下半截审计。
    /// 临时文件先收紧权限再写内容。
    /// </remarks>
    private void Trim()
    {
        var lines = File.ReadAllLines(_path, Encoding.UTF8)
            .Where(static line => !string.IsNullOrWhiteSpace(line))
            .TakeLast(RetainedEntries)
            .ToArray();
        var temporary = _path + ".tmp";
        using (File.Create(temporary))
        {
        }

        FurionSandboxOwnerOnlyAcl.Apply(temporary);
        File.WriteAllLines(temporary, lines, Encoding.UTF8);
        File.Move(temporary, _path, overwrite: true);
    }
}
