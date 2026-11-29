// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

namespace Furion.Plugins.Runtime.ExternalProcess;

/// <summary>
/// 进程型插件公开路径拼接
/// </summary>
internal static class FurionExternalProcessPublicPath
{
    /// <summary>
    /// 拼接公开前缀与应用内路径
    /// </summary>
    /// <param name="publicBasePath">公开前缀，空表示根挂载</param>
    /// <param name="path">应用内路径，空时取根路径</param>
    /// <returns>公开路径</returns>
    public static string Combine(string? publicBasePath, string path)
    {
        var prefix = (publicBasePath ?? string.Empty).TrimEnd('/');
        var suffix = string.IsNullOrWhiteSpace(path) ? "/" : path.TrimStart('/');
        return prefix.Length == 0 ? "/" + suffix : prefix + "/" + suffix;
    }
}
