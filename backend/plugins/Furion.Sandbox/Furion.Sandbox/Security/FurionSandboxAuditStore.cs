// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using System.Text;
using System.Text.Json;

namespace Furion.Sandbox.Security;

/// <summary>
/// 管理操作审计的落盘存储
/// </summary>
/// <remarks>
/// 记录以 JSON 行追加到插件数据目录的 <c>management-audit.jsonl</c>。
/// 文件超过字节上限时只保留最近 2000 条。
/// 读取从新到旧返回，损坏行跳过。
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
    /// 初始化审计存储
    /// </summary>
    /// <param name="dataPath">插件数据目录</param>
    /// <exception cref="ArgumentNullException">数据目录为 null 时抛出</exception>
    /// <exception cref="ArgumentException">数据目录为空或只含空白时抛出</exception>
    public FurionSandboxAuditStore(string dataPath)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataPath);
        _path = Path.Combine(dataPath, FileName);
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

                File.AppendAllText(_path, JsonSerializer.Serialize(entry, s_jsonOptions) + Environment.NewLine, Encoding.UTF8);
                if (new FileInfo(_path).Length > MaxFileBytes)
                {
                    Trim();
                }

                return true;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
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
    {
        var take = Math.Clamp(limit, 1, MaxQueryEntries);
        lock (_sync)
        {
            if (!File.Exists(_path))
            {
                return [];
            }

            string[] lines;
            try
            {
                lines = File.ReadAllLines(_path, Encoding.UTF8);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                return [];
            }

            var entries = new List<FurionSandboxAuditEntry>(take);
            for (var index = lines.Length - 1; index >= 0 && entries.Count < take; index--)
            {
                if (string.IsNullOrWhiteSpace(lines[index]))
                {
                    continue;
                }

                try
                {
                    if (JsonSerializer.Deserialize<FurionSandboxAuditEntry>(lines[index], s_jsonOptions) is { } entry)
                    {
                        entries.Add(entry);
                    }
                }
                catch (JsonException)
                {
                    continue;
                }
            }

            return entries;
        }
    }

    /// <summary>
    /// 把文件收缩到最近一段记录
    /// </summary>
    private void Trim()
    {
        var lines = File.ReadAllLines(_path, Encoding.UTF8)
            .Where(static line => !string.IsNullOrWhiteSpace(line))
            .TakeLast(RetainedEntries)
            .ToArray();
        File.WriteAllLines(_path, lines, Encoding.UTF8);
    }
}
