// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Microsoft.Extensions.Logging;
using System.Text.Json;

namespace Furion.Identity;

/// <summary>
/// 本次启动生成的初始管理员凭据
/// </summary>
/// <remarks>
/// 只在本次启动生成初始管理员时记录，已有管理员或凭据文件已存在时不记录。
/// 凭据文件在初始管理员登录成功后删除，删除失败记录警告并在下次登录重试。
/// </remarks>
/// <param name="dataPath">插件数据目录</param>
/// <param name="logger">日志记录器，默认空表示不记录删除失败</param>
internal sealed class FurionIdentityInitialAdminNotice(string dataPath, ILogger<FurionIdentityInitialAdminNotice>? logger = null)
{
    /// <summary>
    /// 凭据文件里的用户名字段名
    /// </summary>
    private const string UserNamePropertyName = "username";

    /// <summary>
    /// 记录锁
    /// </summary>
    private readonly Lock _gate = new();

    /// <summary>
    /// 用户名
    /// </summary>
    private string? _userName;

    /// <summary>
    /// 凭据文件路径
    /// </summary>
    private string? _path;

    /// <summary>
    /// 记录本次生成的凭据
    /// </summary>
    /// <param name="userName">用户名</param>
    /// <param name="path">凭据文件路径</param>
    public void Record(string userName, string path)
    {
        lock (_gate)
        {
            _userName = userName;
            _path = path;
        }
    }

    /// <summary>
    /// 取本次生成的凭据
    /// </summary>
    /// <returns>没有生成时返回空</returns>
    public (string UserName, string Path)? Snapshot()
    {
        lock (_gate)
        {
            return _userName is null || _path is null
                ? null
                : (_userName, _path);
        }
    }

    /// <summary>
    /// 初始管理员登录成功后删除一次性凭据文件
    /// </summary>
    /// <remarks>
    /// 只删用户名匹配的凭据文件。
    /// 重启后按数据目录里的凭据文件重试删除。
    /// 删除失败不抛出，只记录警告。
    /// </remarks>
    /// <param name="userName">登录成功的用户名</param>
    public void DeleteFor(string userName)
    {
        string? path;
        lock (_gate)
        {
            path = string.Equals(_userName, userName, StringComparison.Ordinal) ? _path : null;
            if (path is not null)
            {
                _userName = null;
                _path = null;
            }
        }

        path ??= ResolveCredentialPath(userName);
        if (path is null)
        {
            return;
        }

        try
        {
            File.Delete(path);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger?.LogWarning(
                exception,
                "The identity initial administrator credentials at {Path} could not be deleted; the plaintext password remains on disk. Delete the file manually after the first sign-in; the deletion is retried on the next sign-in, including after a restart.",
                path);
        }
    }

    /// <summary>
    /// 按数据目录里的凭据文件核对用户名
    /// </summary>
    /// <param name="userName">登录成功的用户名</param>
    /// <returns>用户名匹配时返回文件路径，否则返回空</returns>
    private string? ResolveCredentialPath(string userName)
    {
        var path = Path.Combine(dataPath, FurionIdentityBootstrapper.InitialAdminFileName);
        if (!File.Exists(path))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(File.ReadAllText(path));
            return document.RootElement.TryGetProperty(UserNamePropertyName, out var property)
                && string.Equals(property.GetString(), userName, StringComparison.Ordinal)
                    ? path
                    : null;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }
}
