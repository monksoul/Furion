// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Storage;
using System.Security;

namespace Furion.Web.Frontend;

/// <summary>
/// 插件前端根目录信息
/// </summary>
/// <remarks>
/// 物理文件提供器指向资源目录的绝对路径。
/// 前端基路径为空表示资源直接挂在插件前端根下。
/// </remarks>
/// <param name="InstallPath">安装目录</param>
/// <param name="FrontendPath">资源目录</param>
/// <param name="Entry">入口文件，相对资源目录</param>
/// <param name="BasePath">前端静态资源子路径，空即插件前端根</param>
internal sealed record FurionPluginFrontendRoot(string InstallPath, string FrontendPath, string Entry, string? BasePath) : IDisposable
{
    /// <summary>
    /// 物理文件提供器
    /// </summary>
    public PhysicalFileProvider Provider { get; } = new(Path.GetFullPath(Path.Combine(InstallPath, FrontendPath)));

    /// <summary>
    /// 创建前端物理根，路径非法时返回假
    /// </summary>
    /// <remarks>
    /// 解析失败不抛异常，按没有前端处理。
    /// </remarks>
    /// <param name="installPath">安装目录</param>
    /// <param name="frontendPath">资源目录</param>
    /// <param name="entry">入口文件</param>
    /// <param name="basePath">前端静态资源子路径</param>
    /// <param name="root">创建出的物理根，失败时为空</param>
    /// <returns>创建成功返回真</returns>
    public static bool TryCreate(string installPath, string frontendPath, string entry, string? basePath, [NotNullWhen(true)] out FurionPluginFrontendRoot? root)
    {
        try
        {
            root = new FurionPluginFrontendRoot(installPath, frontendPath, entry, basePath);
            return true;
        }
        catch (Exception exception) when (exception is ArgumentException or IOException or NotSupportedException or SecurityException)
        {
            root = null;
            return false;
        }
    }

    /// <summary>
    /// 物理根是否已释放
    /// </summary>
    /// <remarks>
    /// 释放后不可再用，否则在途请求会读到已释放的提供器。
    /// </remarks>
    public bool IsDisposed => Volatile.Read(ref _disposed) != 0;

    /// <summary>
    /// 判断入口文件是否安全且存在
    /// </summary>
    /// <returns>安全且存在时返回真</returns>
    internal bool HasEntryFile() =>
        FurionPluginPaths.IsSafeRelativePath(Entry) && Provider.GetFileInfo(Entry).Exists;

    /// <summary>
    /// 释放标记
    /// </summary>
    private int _disposed;

    /// <inheritdoc />
    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) == 0)
        {
            Provider.Dispose();
        }
    }
}
