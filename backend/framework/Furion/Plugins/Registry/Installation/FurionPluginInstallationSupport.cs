// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;

namespace Furion.Plugins.Registry;

/// <summary>
/// 插件安装事务的无状态辅助
/// </summary>
internal static class FurionPluginInstallationSupport
{
    /// <summary>
    /// 校验多语言覆盖文件
    /// </summary>
    /// <remarks>
    /// 只校验包根目录下的覆盖文件。
    /// </remarks>
    /// <param name="archive">包 zip</param>
    /// <param name="manifest">基清单</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="FurionPluginPackageException">覆盖文件非法时抛出</exception>
    /// <exception cref="OperationCanceledException">取消令牌触发时抛出</exception>
    public static async Task ValidateLocalizationOverlaysAsync(ZipArchive archive, FurionPluginManifest manifest,
        CancellationToken cancellationToken)
    {
        foreach (var entry in archive.Entries)
        {
            var name = entry.FullName;
            if (name.Contains('/') || !FurionManifestLocalizationFile.TryParse(name, out var culture))
            {
                continue;
            }

            var text = await FurionPluginPackageReader.ReadEntryTextAsync(entry, FurionPluginPackageReader.MaxManifestEntryBytes, cancellationToken).ConfigureAwait(false);
            FurionManifestLocalizationParser.ParseLocalization(text, culture, manifest);
        }
    }

    /// <summary>
    /// 异步复制包流到内存
    /// </summary>
    /// <remarks>
    /// 返回的内存流已回到开头，可以直接读取。
    /// </remarks>
    /// <param name="package">zip 包流</param>
    /// <param name="maxBytes">包字节数上限</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>内存缓冲</returns>
    /// <exception cref="ArgumentNullException">包流为空时抛出</exception>
    /// <exception cref="FurionPluginPackageException">流超过字节上限时抛出</exception>
    public static async Task<MemoryStream> CopyPackageAsync(Stream package, long maxBytes, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(package);
        var capacity = 0;
        if (package.CanSeek)
        {
            var remaining = package.Length - package.Position;
            if (remaining > maxBytes)
            {
                throw FurionPluginPackageException.InvalidPackage($"Package size exceeds the limit {maxBytes} bytes.");
            }

            capacity = remaining <= int.MaxValue ? (int)remaining : 0;
        }

        var buffer = new MemoryStream(capacity);
        var scratch = ArrayPool<byte>.Shared.Rent(81920);
        try
        {
            long total = 0;
            int read;
            while ((read = await package.ReadAsync(scratch, cancellationToken)) > 0)
            {
                total += read;
                if (total > maxBytes)
                {
                    throw FurionPluginPackageException.InvalidPackage($"Package size exceeds the limit {maxBytes} bytes.");
                }

                await buffer.WriteAsync(scratch.AsMemory(0, read), cancellationToken);
            }

            buffer.Position = 0;
            return buffer;
        }
        catch
        {
            await buffer.DisposeAsync();
            throw;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(scratch);
        }
    }

    /// <summary>
    /// 逆序执行安装回滚列表并记录回滚失败
    /// </summary>
    /// <remarks>
    /// 任一异常只记录不中断后续回滚。
    /// 同一批回滚动作只执行一次。
    /// </remarks>
    /// <param name="rollbacks">按注册顺序排列的回滚动作列表</param>
    /// <param name="logger">日志记录器</param>
    public static async Task ExecuteRollbacksAsync(List<Func<Task>> rollbacks, ILogger logger)
    {
        var actions = rollbacks.ToArray();
        rollbacks.Clear();
        foreach (var rollback in actions.Reverse())
        {
            try
            {
                await rollback();
            }
            catch (Exception rollbackError)
            {
                logger.LogError(rollbackError, "Installation rollback action failed.");
            }
        }
    }
}
