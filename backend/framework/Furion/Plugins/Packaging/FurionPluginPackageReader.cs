// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Manifest;
using Furion.Plugins.Storage;

namespace Furion.Plugins.Packaging;

/// <summary>
/// 插件包读取与安全解包
/// </summary>
/// <remarks>
/// 清单必须恰好一份且位于包根，按 UTF-8 读取。
/// 解包拒绝绝对路径、目录穿越和 Windows 保留设备名等不安全条目名。
/// 条目数量与写出字节总量有上限，超过即中止，不可寻址的流上限 128 MiB。
/// </remarks>
internal static class FurionPluginPackageReader
{
    /// <summary>
    /// 清单条目字节上限
    /// </summary>
    internal const long MaxManifestEntryBytes = 1024 * 1024;

    /// <summary>
    /// 解包条目数上限
    /// </summary>
    internal const int MaxEntryCount = 100_000;

    /// <summary>
    /// zip 中央目录结束标记
    /// </summary>
    private const uint EndOfCentralDirectorySignature = 0x06054b50;

    /// <summary>
    /// zip64 中央目录结束标记
    /// </summary>
    private const uint Zip64EndOfCentralDirectorySignature = 0x06064b50;

    /// <summary>
    /// zip64 中央目录结束定位器签名
    /// </summary>
    private const uint Zip64EndOfCentralDirectoryLocatorSignature = 0x07064b50;

    /// <summary>
    /// 构造归档前校验条目数上限
    /// </summary>
    /// <param name="package">可寻址的 zip 包流</param>
    /// <exception cref="ArgumentNullException">包流为空时抛出</exception>
    /// <exception cref="ArgumentException">包流不可寻址时抛出</exception>
    /// <exception cref="FurionPluginPackageException">条目数超过上限或缺少 zip64 记录时抛出</exception>
    internal static void EnsureEntryCountWithinLimit(Stream package)
    {
        ArgumentNullException.ThrowIfNull(package);
        if (!package.CanSeek)
        {
            throw new ArgumentException("The package stream must be seekable.", nameof(package));
        }

        var length = package.Length;
        if (length < 22)
        {
            return;
        }

        var tailLength = (int)Math.Min(length, 22 + 65535);
        var tail = new byte[tailLength];
        package.Position = length - tailLength;
        package.ReadExactly(tail, 0, tailLength);

        var eocd = -1;
        for (var index = tailLength - 22; index >= 0; index--)
        {
            if (ReadUInt32(tail, index) == EndOfCentralDirectorySignature)
            {
                eocd = index;
                break;
            }
        }

        if (eocd < 0)
        {
            package.Position = 0;
            return;
        }

        var entries = ReadUInt16(tail, eocd + 10);
        if (entries == ushort.MaxValue)
        {
            var zip64Entries = ReadZip64EntryCount(package, tail, eocd, length);
            if (zip64Entries is null)
            {
                throw FurionPluginPackageException.InvalidPackage(
                    "The package declares the maximum classic entry count without a zip64 end of central directory record; the archive is rejected before parsing.");
            }

            if (zip64Entries.Value > MaxEntryCount)
            {
                throw FurionPluginPackageException.InvalidPackage(
                    $"The package contains more than {MaxEntryCount} entries; the archive is rejected before parsing.");
            }
        }
        else if ((int)entries > MaxEntryCount)
        {
            throw FurionPluginPackageException.InvalidPackage(
                $"The package contains more than {MaxEntryCount} entries; the archive is rejected before parsing.");
        }

        package.Position = 0;
    }

    /// <summary>
    /// 读取 zip64 记录的条目数
    /// </summary>
    /// <param name="package">可寻址的 zip 包流</param>
    /// <param name="tail">归档尾部字节</param>
    /// <param name="eocd">中央目录结束标记在尾部字节中的偏移</param>
    /// <param name="length">归档总字节数</param>
    /// <returns>zip64 记录里的条目数，没有时为空</returns>
    private static ulong? ReadZip64EntryCount(Stream package, byte[] tail, int eocd, long length)
    {
        var locator = -1;
        for (var index = eocd - 20; index >= 0; index--)
        {
            if (ReadUInt32(tail, index) == Zip64EndOfCentralDirectoryLocatorSignature)
            {
                locator = index;
                break;
            }
        }

        if (locator < 0)
        {
            return null;
        }

        var zip64Offset = ReadUInt64(tail, locator + 8);
        if (zip64Offset > (ulong)length || (ulong)length - zip64Offset < 56)
        {
            return null;
        }

        var record = new byte[56];
        package.Position = (long)zip64Offset;
        package.ReadExactly(record, 0, record.Length);
        return ReadUInt32(record, 0) == Zip64EndOfCentralDirectorySignature ? ReadUInt64(record, 32) : null;
    }

    /// <summary>
    /// 校验已打开归档的条目数上限
    /// </summary>
    /// <param name="archive">zip 归档</param>
    /// <exception cref="FurionPluginPackageException">条目数超过上限时抛出</exception>
    private static void EnsureEntryCountWithinLimit(ZipArchive archive)
    {
        if (archive.Entries.Count > MaxEntryCount)
        {
            throw FurionPluginPackageException.InvalidPackage(
                $"The package contains more than {MaxEntryCount} entries; the archive is rejected after parsing.");
        }
    }

    /// <summary>
    /// 读取小端 16 位无符号整数
    /// </summary>
    /// <param name="buffer">小端字节缓冲区</param>
    /// <param name="offset">起始字节偏移</param>
    /// <returns>16 位无符号整数</returns>
    private static ushort ReadUInt16(ReadOnlySpan<byte> buffer, int offset) =>
        (ushort)(buffer[offset] | (buffer[offset + 1] << 8));

    /// <summary>
    /// 读取小端 32 位无符号整数
    /// </summary>
    /// <param name="buffer">小端字节缓冲区</param>
    /// <param name="offset">起始字节偏移</param>
    /// <returns>32 位无符号整数</returns>
    private static uint ReadUInt32(ReadOnlySpan<byte> buffer, int offset) =>
        (uint)(buffer[offset] | (buffer[offset + 1] << 8) | (buffer[offset + 2] << 16) | (buffer[offset + 3] << 24));

    /// <summary>
    /// 读取小端 64 位无符号整数
    /// </summary>
    /// <param name="buffer">小端字节缓冲区</param>
    /// <param name="offset">起始字节偏移</param>
    /// <returns>64 位无符号整数</returns>
    private static ulong ReadUInt64(ReadOnlySpan<byte> buffer, int offset) =>
        ReadUInt32(buffer, offset) | ((ulong)ReadUInt32(buffer, offset + 4) << 32);

    /// <summary>
    /// 按上限读取归档条目的 UTF-8 文本
    /// </summary>
    /// <remarks>
    /// 按真实解压字节封顶，压缩炸弹不会整体读入内存。
    /// </remarks>
    /// <param name="entry">归档条目</param>
    /// <param name="maxBytes">解压字节上限</param>
    /// <returns>条目文本</returns>
    /// <exception cref="ArgumentNullException">归档条目为空时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">解压字节上限为负数时抛出</exception>
    /// <exception cref="FurionPluginPackageException">条目超过字节上限时抛出</exception>
    internal static string ReadEntryText(ZipArchiveEntry entry, long maxBytes)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
        if (entry.Length > maxBytes)
        {
            throw FurionPluginPackageException.InvalidPackage(
                $"The package entry '{entry.FullName}' exceeds the {maxBytes} byte limit.");
        }

        using var memory = CopyEntryToMemory(entry, maxBytes);
        memory.Position = 0;
        using var reader = new StreamReader(memory, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    /// <summary>
    /// 按上限异步读取条目的 UTF-8 文本
    /// </summary>
    /// <remarks>
    /// 按真实解压字节封顶，压缩炸弹不会整体读入内存。
    /// </remarks>
    /// <param name="entry">归档条目</param>
    /// <param name="maxBytes">解压字节上限</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>条目文本</returns>
    /// <exception cref="ArgumentNullException">归档条目为空时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">解压字节上限为负数时抛出</exception>
    /// <exception cref="FurionPluginPackageException">条目超过字节上限时抛出</exception>
    internal static async Task<string> ReadEntryTextAsync(ZipArchiveEntry entry, long maxBytes,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(entry);
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
        if (entry.Length > maxBytes)
        {
            throw FurionPluginPackageException.InvalidPackage(
                $"The package entry '{entry.FullName}' exceeds the {maxBytes} byte limit.");
        }

        using var memory = await CopyEntryToMemoryAsync(entry, maxBytes, cancellationToken).ConfigureAwait(false);
        memory.Position = 0;
        using var reader = new StreamReader(memory, Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return await reader.ReadToEndAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>
    /// 复制条目到内存，按解压字节封顶
    /// </summary>
    /// <param name="entry">归档条目</param>
    /// <param name="maxBytes">字节上限</param>
    /// <returns>内存缓冲</returns>
    /// <exception cref="FurionPluginPackageException">真实解压字节超过上限时抛出</exception>
    private static MemoryStream CopyEntryToMemory(ZipArchiveEntry entry, long maxBytes)
    {
        using var source = entry.Open();
        var memory = new MemoryStream();
        var buffer = ArrayPool<byte>.Shared.Rent(8192);
        try
        {
            long total = 0;
            int read;
            while ((read = source.Read(buffer, 0, buffer.Length)) > 0)
            {
                total += read;
                if (total > maxBytes)
                {
                    throw FurionPluginPackageException.InvalidPackage(
                        $"The package entry '{entry.FullName}' expands beyond the {maxBytes} byte limit.");
                }

                memory.Write(buffer, 0, read);
            }

            return memory;
        }
        catch
        {
            memory.Dispose();
            throw;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// 异步复制条目到内存，按解压字节封顶
    /// </summary>
    /// <param name="entry">归档条目</param>
    /// <param name="maxBytes">字节上限</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <returns>内存缓冲</returns>
    /// <exception cref="FurionPluginPackageException">真实解压字节超过上限时抛出</exception>
    private static async Task<MemoryStream> CopyEntryToMemoryAsync(ZipArchiveEntry entry, long maxBytes,
        CancellationToken cancellationToken)
    {
        await using var source = await entry.OpenAsync(cancellationToken);
        var memory = new MemoryStream();
        var buffer = ArrayPool<byte>.Shared.Rent(8192);
        try
        {
            long total = 0;
            int read;
            while ((read = await source.ReadAsync(buffer.AsMemory(0, buffer.Length), cancellationToken)
                       .ConfigureAwait(false)) > 0)
            {
                total += read;
                if (total > maxBytes)
                {
                    throw FurionPluginPackageException.InvalidPackage(
                        $"The package entry '{entry.FullName}' expands beyond the {maxBytes} byte limit.");
                }

                await memory.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
            }

            return memory;
        }
        catch
        {
            await memory.DisposeAsync();
            throw;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// 从包流读取插件清单
    /// </summary>
    /// <param name="package">zip 包流</param>
    /// <returns>插件清单</returns>
    /// <exception cref="ArgumentNullException">包流为空时抛出</exception>
    /// <exception cref="FurionPluginPackageException">包非法、清单缺失或清单不合法时抛出</exception>
    public static FurionPluginManifest ReadManifest(Stream package)
    {
        ArgumentNullException.ThrowIfNull(package);
        if (package.CanSeek)
        {
            using var zip = OpenArchiveDirect(package);
            return ReadManifest(zip);
        }

        using var buffer = CopyToMemory(package, MaxBufferedPackageBytes);
        using var buffered = OpenArchive(buffer);
        return ReadManifest(buffered);
    }

    /// <summary>
    /// 从包归档读取插件清单
    /// </summary>
    /// <param name="archive">zip 归档</param>
    /// <returns>插件清单</returns>
    /// <exception cref="ArgumentNullException">归档为空时抛出</exception>
    /// <exception cref="FurionPluginPackageException">清单缺失、不在包根、重复或不合法时抛出</exception>
    public static FurionPluginManifest ReadManifest(ZipArchive archive)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ZipArchiveEntry? entry = null;
        var rootManifests = 0;
        foreach (var candidate in archive.Entries)
        {
            if (!IsManifestEntryName(candidate.FullName, out var atRoot))
            {
                continue;
            }

            if (!atRoot)
            {
                throw FurionPluginPackageException.InvalidPackage(
                    $"The package contains a nested {FurionDefaults.ManifestFileName} entry '{candidate.FullName}'; the manifest must live at the package root.");
            }

            rootManifests++;
            entry ??= candidate;
        }

        if (entry is null)
        {
            throw FurionPluginPackageException.ManifestNotFound();
        }

        if (rootManifests > 1)
        {
            throw FurionPluginPackageException.InvalidPackage(
                $"The package contains {rootManifests} {FurionDefaults.ManifestFileName} entries at its root; exactly one is allowed.");
        }

        switch (entry.Length)
        {
            case > MaxManifestEntryBytes:
                throw FurionPluginPackageException.InvalidPackage(
                    $"The {FurionDefaults.ManifestFileName} entry exceeds the {MaxManifestEntryBytes} byte limit.");
            case < 0:
                throw FurionPluginPackageException.InvalidPackage(
                    $"The {FurionDefaults.ManifestFileName} entry has no readable length.");
        }

        var length = (int)entry.Length;
        var buffer = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            using var stream = entry.Open();
            stream.ReadExactly(buffer, 0, length);
            return FurionPluginManifestParser.Parse(buffer.AsSpan(0, length));
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            throw FurionPluginPackageException.InvalidPackage("The package manifest entry could not be read: " +
                                                              ex.Message);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    /// <summary>
    /// 判断条目名是否为包根清单
    /// </summary>
    /// <param name="entryName">归档条目名</param>
    /// <param name="atRoot">是否位于包根</param>
    /// <returns>是否为插件清单条目</returns>
    private static bool IsManifestEntryName(string entryName, out bool atRoot)
    {
        var name = entryName.Replace('\\', '/');
        var separator = name.LastIndexOf('/');
        atRoot = separator < 0;
        return string.Equals(atRoot ? name : name[(separator + 1)..], FurionDefaults.ManifestFileName,
            StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// 校验清单声明的静态文件都在包内
    /// </summary>
    /// <remarks>
    /// 路径按大小写敏感比较，各平台判定一致。
    /// </remarks>
    /// <param name="archive">zip 归档</param>
    /// <param name="manifest">插件清单</param>
    /// <exception cref="ArgumentNullException">归档或清单为空时抛出</exception>
    /// <exception cref="FurionPluginPackageException">文件端点或前端图标未命中包内文件时抛出</exception>
    public static void ValidateContentFiles(ZipArchive archive, FurionPluginManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentNullException.ThrowIfNull(manifest);
        var files = new HashSet<string>(
            archive.Entries.Where(static entry => !entry.FullName.EndsWith('/') && !entry.FullName.EndsWith('\\'))
                .Select(static entry => entry.FullName.Replace('\\', '/')), StringComparer.Ordinal);
        foreach (var endpoint in manifest.Endpoints)
        {
            if (endpoint.File is not null && !files.Contains(endpoint.File.Replace('\\', '/')))
            {
                throw FurionPluginPackageException.InvalidPackage(
                    $"Endpoint '{endpoint.Method} {endpoint.Path}' file '{endpoint.File}' is not present in the package.");
            }
        }

        var icon = manifest.Frontend?.Icon;
        if (string.IsNullOrWhiteSpace(icon))
        {
            return;
        }

        var root = manifest.Frontend!.Path.Replace('\\', '/').Trim('/');
        var relative = icon.Replace('\\', '/').TrimStart('/');
        var expected = root.Length == 0 ? relative : root + "/" + relative;
        if (!files.Contains(expected))
        {
            throw FurionPluginPackageException.InvalidPackage(
                $"Frontend icon '{icon}' is not present in the package at '{expected}'.");
        }
    }

    /// <summary>
    /// 安全解包到目标目录
    /// </summary>
    /// <param name="package">zip 包流</param>
    /// <param name="destinationDirectory">目标目录</param>
    /// <param name="maxExtractedBytes">解包总量字节上限</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentNullException">包流为空或目标目录为空时抛出</exception>
    /// <exception cref="ArgumentException">目标目录为空或只含空白时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">解包总量上限为负数时抛出</exception>
    /// <exception cref="FurionPluginPackageException">包非法、条目非法或超出上限时抛出</exception>
    public static void ExtractTo(Stream package, string destinationDirectory, long maxExtractedBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(package);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationDirectory);
        ArgumentOutOfRangeException.ThrowIfNegative(maxExtractedBytes);
        if (package.CanSeek)
        {
            using var zip = OpenArchiveDirect(package);
            ExtractTo(zip, destinationDirectory, maxExtractedBytes, cancellationToken);
            return;
        }

        using var buffer = CopyToMemory(package, Math.Min(maxExtractedBytes, MaxBufferedPackageBytes));
        using var buffered = OpenArchive(buffer);
        ExtractTo(buffered, destinationDirectory, maxExtractedBytes, cancellationToken);
    }

    /// <summary>
    /// 安全解包归档到目标目录
    /// </summary>
    /// <param name="archive">zip 归档</param>
    /// <param name="destinationDirectory">目标目录</param>
    /// <param name="maxExtractedBytes">解包总量字节上限</param>
    /// <param name="cancellationToken">取消令牌</param>
    /// <exception cref="ArgumentNullException">归档为空或目标目录为空时抛出</exception>
    /// <exception cref="ArgumentException">目标目录为空或只含空白时抛出</exception>
    /// <exception cref="ArgumentOutOfRangeException">解包总量上限为负数时抛出</exception>
    /// <exception cref="FurionPluginPackageException">条目非法或超出上限时抛出</exception>
    public static void ExtractTo(ZipArchive archive, string destinationDirectory, long maxExtractedBytes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(archive);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationDirectory);
        ArgumentOutOfRangeException.ThrowIfNegative(maxExtractedBytes);
        var entries = archive.Entries;
        if (entries.Count > MaxEntryCount)
        {
            throw FurionPluginPackageException.InvalidPackage(
                $"The package contains more than {MaxEntryCount} entries.");
        }

        var root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(destinationDirectory));
        Directory.CreateDirectory(root);

        var seen = new HashSet<string>(OperatingSystem.IsWindows() || OperatingSystem.IsMacOS()
            ? StringComparer.OrdinalIgnoreCase
            : StringComparer.Ordinal);
        long declared = 0;
        long written = 0;
        foreach (var entry in entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (!IsSafeEntryName(entry.FullName))
            {
                throw FurionPluginPackageException.InvalidPackage(
                    $"Package entry '{entry.FullName}' is not a safe relative path.");
            }

            if (IsSymbolicLink(entry))
            {
                throw FurionPluginPackageException.InvalidPackage(
                    $"Package entry '{entry.FullName}' is a symbolic link; symbolic links are not allowed in a plugin package.");
            }

            var normalizedName = entry.FullName.Replace('\\', '/');
            var relative = normalizedName.Replace('/', Path.DirectorySeparatorChar);
            var target = Path.GetFullPath(Path.Combine(root, relative));
            if (!FurionPluginPaths.IsWithin(root, target))
            {
                throw FurionPluginPackageException.InvalidPackage(
                    $"Package entry '{entry.FullName}' escapes the destination directory.");
            }

            if (!seen.Add(target))
            {
                throw FurionPluginPackageException.InvalidPackage(
                    $"Package entry '{entry.FullName}' is duplicated after path normalization; extraction would silently overwrite an earlier file.");
            }

            if (normalizedName.EndsWith('/'))
            {
                if (File.Exists(target))
                {
                    throw FurionPluginPackageException.InvalidPackage(
                        $"Package entry '{entry.FullName}' uses a file as a directory; the package layout is invalid.");
                }

                Directory.CreateDirectory(target);
                continue;
            }

            if (Directory.Exists(target))
            {
                throw FurionPluginPackageException.InvalidPackage(
                    $"Package entry '{entry.FullName}' collides with an existing directory; the package layout is invalid.");
            }

            declared += entry.Length;
            if (declared > maxExtractedBytes)
            {
                throw FurionPluginPackageException.InvalidPackage(
                    $"The package expands beyond the {maxExtractedBytes} byte extraction limit.");
            }

            var parent = Path.GetDirectoryName(target)!;
            if (File.Exists(parent))
            {
                throw FurionPluginPackageException.InvalidPackage(
                    $"Package entry '{entry.FullName}' uses a file as a directory; the package layout is invalid.");
            }

            Directory.CreateDirectory(parent);
            written = ExtractEntry(entry, target, written, maxExtractedBytes);
        }
    }

    /// <summary>
    /// 判断归档条目是否为符号链接
    /// </summary>
    /// <remarks>
    /// Windows 创建的条目识别不到符号链接标记。
    /// </remarks>
    /// <param name="entry">归档条目</param>
    /// <returns>是符号链接时返回真</returns>
    private static bool IsSymbolicLink(ZipArchiveEntry entry) => ((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000;

    /// <summary>
    /// 判断条目名是否可安全解包
    /// </summary>
    /// <param name="entryName">归档条目名</param>
    /// <returns>是否安全</returns>
    internal static bool IsSafeEntryName(string entryName) => FurionPluginPaths.IsSafeEntryName(entryName);

    /// <summary>
    /// 解包单个条目并按真实字节累计
    /// </summary>
    /// <remarks>
    /// 按真实解压字节封顶，声明的条目大小不作依据。
    /// </remarks>
    /// <param name="entry">归档条目</param>
    /// <param name="target">目标绝对路径</param>
    /// <param name="written">已写入字节数</param>
    /// <param name="maxExtractedBytes">解包总量字节上限</param>
    /// <returns>累计写入字节数</returns>
    /// <exception cref="FurionPluginPackageException">真实解压字节超过上限或条目解压失败时抛出</exception>
    private static long ExtractEntry(ZipArchiveEntry entry, string target, long written, long maxExtractedBytes)
    {
        using var source = entry.Open();
        var scratch = ArrayPool<byte>.Shared.Rent(81920);
        var completed = false;
        try
        {
            using (var destination = File.Create(target))
            {
                int read;
                while ((read = source.Read(scratch, 0, scratch.Length)) > 0)
                {
                    written += read;
                    if (written > maxExtractedBytes)
                    {
                        throw FurionPluginPackageException.InvalidPackage(
                            $"The package expands beyond the {maxExtractedBytes} byte extraction limit.");
                    }

                    destination.Write(scratch, 0, read);
                }
            }

            completed = true;
            File.SetLastWriteTimeUtc(target, entry.LastWriteTime.UtcDateTime);
            if (!OperatingSystem.IsWindows())
            {
                var mode = (UnixFileMode)((entry.ExternalAttributes >> 16) & 0x1FF);
                if ((mode & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0)
                {
                    File.SetUnixFileMode(target, mode);
                }
            }

            return written;
        }
        catch (InvalidDataException ex)
        {
            throw FurionPluginPackageException.InvalidPackage(
                $"Package entry '{entry.FullName}' could not be extracted: {ex.Message}");
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(scratch);
            if (!completed)
            {
                TryDeleteFile(target);
            }
        }
    }

    /// <summary>
    /// 删除解包中断留下的半截文件
    /// </summary>
    /// <remarks>
    /// 删除失败不覆盖原始异常，半截文件留在目标目录内。
    /// </remarks>
    /// <param name="path">文件路径</param>
    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
        }
    }

    /// <summary>
    /// 打开 zip 归档
    /// </summary>
    /// <param name="buffer">归档字节，所有权始终归调用方</param>
    /// <returns>zip 归档</returns>
    /// <exception cref="ArgumentNullException">缓冲为空时抛出</exception>
    /// <exception cref="FurionPluginPackageException">缓冲不是合法 zip 归档或条目数超限时抛出</exception>
    public static ZipArchive OpenArchive(MemoryStream buffer)
    {
        ArgumentNullException.ThrowIfNull(buffer);
        buffer.Position = 0;
        EnsureEntryCountWithinLimit(buffer);
        buffer.Position = 0;
        ZipArchive archive;
        try
        {
            archive = new ZipArchive(buffer, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or NotSupportedException
                                       or ArgumentException)
        {
            throw FurionPluginPackageException.InvalidPackage("The package is not a valid zip archive: " + ex.Message);
        }

        try
        {
            EnsureEntryCountWithinLimit(archive);
            return archive;
        }
        catch
        {
            archive.Dispose();
            throw;
        }
    }

    /// <summary>
    /// 复制包流到内存
    /// </summary>
    /// <param name="package">zip 包流</param>
    /// <param name="maxBytes">缓冲字节上限</param>
    /// <returns>内存缓冲</returns>
    /// <exception cref="ArgumentOutOfRangeException">缓冲字节上限为负数时抛出</exception>
    /// <exception cref="FurionPluginPackageException">流超过字节上限时抛出</exception>
    internal static MemoryStream CopyToMemory(Stream package, long maxBytes)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(maxBytes);
        if (package.CanSeek)
        {
            package.Position = 0;
        }

        var buffer = new MemoryStream();
        var scratch = ArrayPool<byte>.Shared.Rent(81920);
        try
        {
            long total = 0;
            int read;
            while ((read = package.Read(scratch, 0, scratch.Length)) > 0)
            {
                total += read;
                if (total > maxBytes)
                {
                    throw FurionPluginPackageException.InvalidPackage(
                        $"Package size exceeds the limit {maxBytes} bytes.");
                }

                buffer.Write(scratch, 0, read);
            }

            return buffer;
        }
        catch
        {
            buffer.Dispose();
            throw;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(scratch);
        }
    }

    /// <summary>
    /// 打开可寻址包流归档
    /// </summary>
    /// <param name="package">zip 包流</param>
    /// <returns>zip 归档</returns>
    /// <exception cref="ArgumentNullException">包流为空时抛出</exception>
    /// <exception cref="FurionPluginPackageException">流不是合法 zip 归档或条目数超限时抛出</exception>
    internal static ZipArchive OpenArchiveDirect(Stream package)
    {
        ArgumentNullException.ThrowIfNull(package);
        if (package.CanSeek)
        {
            package.Position = 0;
            EnsureEntryCountWithinLimit(package);
            package.Position = 0;
        }

        ZipArchive archive;
        try
        {
            archive = new ZipArchive(package, ZipArchiveMode.Read, leaveOpen: true);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or NotSupportedException
                                       or ArgumentException)
        {
            throw FurionPluginPackageException.InvalidPackage("The package is not a valid zip archive: " + ex.Message);
        }

        try
        {
            EnsureEntryCountWithinLimit(archive);
            return archive;
        }
        catch
        {
            archive.Dispose();
            throw;
        }
    }

    /// <summary>
    /// 不可寻址流缓冲字节上限
    /// </summary>
    /// <remarks>
    /// 可寻址流直接打开，不受本上限约束。
    /// </remarks>
    private const long MaxBufferedPackageBytes = 128 * 1024 * 1024;
}
