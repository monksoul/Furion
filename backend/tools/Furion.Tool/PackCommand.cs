// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Pack;
using Furion.Plugins.Manifest;
using Furion.Plugins.Packaging;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Furion.Tool;

/// <summary>
/// pack 与 schema 子命令处理器
/// </summary>
/// <remarks>
/// 把以 <c>furion-plugin.json</c> 为根的暂存目录打成 .fpkg 插件包。
/// schema 导出插件清单 JSON Schema。
/// </remarks>
internal static class PackCommand
{
    /// <summary>
    /// 执行 pack 子命令
    /// </summary>
    /// <param name="args">pack 之后的命令行参数</param>
    /// <returns>成功为 0，参数错误为 2，打包校验失败为 3，签名材料错误为 4，IO 失败为 5，其他失败为 1</returns>
    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length > 0 && args[0] is "-h" or "--help")
        {
            PrintPackUsage();
            return 0;
        }

        if (!TryParse(args, out var settings, out var error))
        {
            CliOutput.WriteFailure("pack", new CliFailure(CliErrorCodes.Usage, error ?? "Invalid arguments.", "Run 'furion pack --help' for the options."));
            return CliExitCodes.UsageError;
        }

        try
        {
            var (keyPath, keyPem) = ResolveSigningKey(settings);
            var options = new FurionPackOptions
            {
                SourceDirectory = settings.Source!,
                OutputPath = settings.Output!,
                AuthorKeyPath = keyPath,
                AuthorPrivateKeyPem = keyPem,
                Signer = settings.Signer,
                SignatureVersion = settings.SignatureVersion ?? IFurionPackageSignature.CurrentVersion,
                SignedAtUtc = settings.SignedAtUtc,
                IncludeSymbols = !settings.NoSymbols,
                IncludeXmlDocs = settings.IncludeXml,
                AllowResign = settings.AllowResign
            };

            var result = await new FurionPacker().PackAsync(options, CliAmbient.CancellationToken).ConfigureAwait(false);
            if (CliAmbient.Globals.Json)
            {
                CliOutput.WriteSuccess("pack", new
                {
                    pluginId = result.PluginId,
                    version = result.Version,
                    outputPath = result.OutputPath,
                    fileCount = result.FileCount,
                    signed = result.Signed,
                    fingerprint = result.Fingerprint,
                    excludedProvidedAssemblies = result.ExcludedProvidedAssemblies,
                    warnings = result.Warnings
                });
            }
            else
            {
                CliOutput.WriteResult($"Packaged plugin {result.PluginId}" + (result.Version is null ? string.Empty : $" {result.Version}") + $": {result.OutputPath}");
                CliOutput.WriteResult($"Files in package: {result.FileCount}");
                if (result.ExcludedProvidedAssemblies is { Count: > 0 } excluded)
                {
                    CliOutput.WriteResult($"Provided by the host or provider plugins and not bundled: {string.Join(", ", excluded)}");
                }

                CliOutput.WriteResult(result.Signed ? $"Signed (author public key fingerprint: {result.Fingerprint})" : "Unsigned (no author private key provided); a Strict-trust host rejects unsigned packages. Sign with --key-file <author.pem> --signer \"<Name> <mail>\" before installing, or set the host PackageTrustPolicy to Warn.");
                if (result.Warnings is { Count: > 0 } warnings)
                {
                    foreach (var warning in warnings)
                    {
                        CliOutput.WriteHuman($"Warning: {warning}");
                    }
                }
            }

            return CliExitCodes.Success;
        }
        catch (FurionPackException exception)
        {
            ReportPackFailure(exception.Code, exception.Message);
            return exception.Code switch
            {
                not null when exception.Code.StartsWith(FurionPackCodes.SigningKeyPrefix, StringComparison.Ordinal) => CliExitCodes.SignatureTrustError,
                not null when exception.Code.StartsWith(FurionPackCodes.IoPrefix + ".", StringComparison.Ordinal) => CliExitCodes.IOError,
                not null when exception.Code.StartsWith(FurionPackCodes.PackagePrefix, StringComparison.Ordinal)
                    || exception.Code.StartsWith(FurionPackCodes.TargetFrameworkPrefix, StringComparison.Ordinal) => CliExitCodes.PackValidationError,
                _ => CliExitCodes.InternalError
            };
        }
        catch (CryptographicException exception)
        {
            ReportPackFailure(FurionPackCodes.SigningKeyInvalid, "The signing key cannot sign the package: " + exception.Message);
            return CliExitCodes.SignatureTrustError;
        }
        catch (UnauthorizedAccessException exception)
        {
            ReportPackFailure(FurionPackCodes.IoAccessDenied, "Access to the output path or the source directory was denied: " + exception.Message);
            return CliExitCodes.IOError;
        }
        catch (IOException exception)
        {
            ReportPackFailure(CliErrorCodes.OutputUnwritable, "Failed to write the output package: " + exception.Message);
            return CliExitCodes.IOError;
        }
    }

    /// <summary>
    /// 按优先级解析签名私钥来源
    /// </summary>
    /// <param name="settings">pack 参数解析结果</param>
    /// <returns>私钥路径与 PEM 内容，都没有时为空</returns>
    /// <exception cref="FurionPackException">私钥路径含 PEM 内容时抛出</exception>
    private static (string? KeyPath, string? KeyPem) ResolveSigningKey(PackSettings settings)
    {
        if (!string.IsNullOrWhiteSpace(settings.KeyPath))
        {
            if (settings.KeyPath.Contains("-----BEGIN", StringComparison.Ordinal))
            {
                throw new FurionPackException(
                    "The --key-file argument expects a PEM file path, not the PEM content itself.",
                    FurionPackCodes.SigningKeyInvalid);
            }

            return (settings.KeyPath, null);
        }

        var pemFile = Environment.GetEnvironmentVariable("FURION_SIGNING_KEY_FILE");
        if (!string.IsNullOrWhiteSpace(pemFile))
        {
            return (pemFile, null);
        }

        var pem = Environment.GetEnvironmentVariable("FURION_SIGNING_KEY");
        if (!string.IsNullOrWhiteSpace(pem))
        {
            return (null, pem);
        }

        return (null, null);
    }

    /// <summary>
    /// 输出打包失败
    /// </summary>
    /// <param name="code">冻结错误码</param>
    /// <param name="message">异常消息</param>
    private static void ReportPackFailure(string? code, string message)
    {
        var remediation = ResolveRemediation(code);
        var separatorIndex = message.IndexOf(" Fix: ", StringComparison.Ordinal);
        if (separatorIndex >= 0)
        {
            if (string.IsNullOrWhiteSpace(remediation))
            {
                remediation = message[(separatorIndex + " Fix: ".Length)..];
            }

            message = message[..separatorIndex];
        }

        var (command, snippet) = ResolveRemediationAction(code);
        CliOutput.WriteFailure("pack", new CliFailure(code ?? CliErrorCodes.PackageUnreadable, message, remediation,
            command, snippet));
    }

    /// <summary>
    /// 按错误码给出可直接粘贴的命令或代码片段
    /// </summary>
    /// <param name="code">冻结错误码</param>
    /// <returns>可粘贴命令与代码片段，没有对应动作时两项都为空</returns>
    private static (string? Command, string? Snippet) ResolveRemediationAction(string? code) => code switch
    {
        FurionPackCodes.SigningKeyMissing => ("furion pack -s <staging> -o <name>.fpkg --key-file <author.pem> --signer \"<Name> <mail>\"", null),
        FurionPackCodes.SigningKeyNotFound => ("furion pack -s <staging> -o <name>.fpkg --key-file <existing-author.pem>", null),
        FurionPackCodes.SigningKeyInvalid => ("openssl rsa -in author.pem -out author.pkcs8.pem && furion pack -s <staging> -o <name>.fpkg --key-file author.pkcs8.pem", null),
        FurionPackCodes.SigningKeyConflict => ("furion pack -s <staging> -o <name>.fpkg --key-file <author.pem>", null),
        FurionPackCodes.IoSourceNotFound => ("furion pack -s <build-output-dir> -o <name>.fpkg", null),
        FurionPackCodes.IoOutputOverwritesSource => ("furion pack -s <staging> -o <name>.fpkg --allow-resign", null),
        FurionPackCodes.PackageManifestNotFound => (null, "{ \"id\": \"<plugin-id>\", \"name\": \"<plugin>\", \"version\": \"1.0.0\" }"),
        FurionPackCodes.PackageEntryMissingContract => (null, "<PackageReference Include=\"Furion.Abstractions\" Version=\"<FurionVersion>\" />"),
        FurionPackCodes.PackageEntryNotPlugin => (null, "public sealed class MyPlugin : Furion.Plugins.IFurionPlugin"),
        FurionPackCodes.PackageEntryConstructorInvalid => (null, "public MyPlugin() { }"),
        FurionPackCodes.TargetFrameworkIncompatible => ("dotnet build -c Release", null),
        _ => (null, null)
    };

    /// <summary>
    /// 按错误码给出修复建议
    /// </summary>
    /// <param name="code">冻结错误码</param>
    /// <returns>修复建议，没有对应建议时为空</returns>
    private static string ResolveRemediation(string? code) => code switch
    {
        FurionPackCodes.IoSourceNotFound => "Pass -s with the directory that directly contains furion-plugin.json, usually bin/Release/net11.0.",
        FurionPackCodes.IoOutputOverwritesSource => "Pass --allow-resign to replace a signed package intentionally, sign with the same author key, or choose -o outside the directory passed to -s.",
        FurionPackCodes.IoAccessDenied => "Close or move whatever holds the output path, or choose -o in a directory the current account can write.",
        FurionPackCodes.PackageManifestNotFound => "Copy furion-plugin.json into the root of the staging directory passed to -s, usually the build output directory.",
        FurionPackCodes.PackageEndpointFileMissing => "Copy the file named by the endpoint's file field into the staging directory, or fix the file path in furion-plugin.json.",
        FurionPackCodes.TargetFrameworkIncompatible => "Rebuild the plugin with the .NET 11 SDK and keep the entry assembly under lib/{targetFramework}/, or name the staging directory after the entry target framework.",
        FurionPackCodes.PackageSourceNotStaging => "Pass the build output directory, not the project directory.",
        FurionPackCodes.PackageInvalidManifest => "Compare furion-plugin.json with the schema printed by 'furion schema'.",
        FurionPackCodes.PackageInvalid => "Pack the build output directory whose root contains furion-plugin.json and no unexpected entries.",
        FurionPackCodes.PackageEntryNotPlugin => "Implement IFurionPlugin in the entry assembly and reference only Furion.Abstractions.",
        FurionPackCodes.PackageEntryConstructorInvalid => "Give the IFurionPlugin implementation a public parameterless constructor.",
        FurionPackCodes.PackageEntryMissingContract => "Reference Furion.Abstractions from the plugin project.",
        FurionPackCodes.PackageSharedContractMissing => "Remove the missing name from sharedContracts or put the contract assembly in the staging directory.",
        FurionPackCodes.SigningKeyMissing => "Pass --key-file <pem> and --signer \"Name <mail>\", or set FURION_SIGNING_KEY_FILE.",
        FurionPackCodes.SigningKeyNotFound => "Check that the --key-file path exists.",
        FurionPackCodes.SigningKeyInvalid => "Use an RSA private key in unencrypted PKCS#8 or PKCS#1 PEM form.",
        FurionPackCodes.SigningKeyConflict => "Pass only one signing key source: --key-file, FURION_SIGNING_KEY_FILE, or FURION_SIGNING_KEY.",
        CliErrorCodes.OutputUnwritable => "Choose -o in a writable directory and make sure the output file is not locked by another process.",
        _ => string.Empty
    };

    /// <summary>
    /// 执行 schema 子命令
    /// </summary>
    /// <param name="args">schema 之后的命令行参数</param>
    /// <returns>成功为 0，参数错误为 2</returns>
    public static async Task<int> RunSchemaAsync(string[] args)
    {
        if (args.Length > 0 && args[0] is "-h" or "--help")
        {
            PrintSchemaUsage();
            return 0;
        }

        var unknown = Array.Find(args, static argument => argument.StartsWith('-'));
        if (unknown is not null)
        {
            CliOutput.WriteFailure("schema", new CliFailure(CliErrorCodes.Usage, $"Unknown argument: {unknown}", "Run 'furion schema --help' for the options."));
            if (!CliOutput.Json)
            {
                PrintSchemaUsage();
            }

            return CliExitCodes.UsageError;
        }

        if (args.Length > 1)
        {
            CliOutput.WriteFailure("schema", new CliFailure(CliErrorCodes.Usage, $"Unexpected argument: {args[1]}", "Run 'furion schema --help' for the options."));
            if (!CliOutput.Json)
            {
                PrintSchemaUsage();
            }

            return CliExitCodes.UsageError;
        }

        var outputPath = args.Length > 0 ? args[0] : null;
        var text = FurionPluginManifestSchema.Text;
        if (string.IsNullOrWhiteSpace(outputPath))
        {
            if (CliOutput.Json)
            {
                using var document = JsonDocument.Parse(text);
                CliOutput.WriteSuccess("schema", document.RootElement.Clone());
            }
            else
            {
                Console.Write(text);
            }

            return 0;
        }

        var fullPath = Path.GetFullPath(outputPath);
        var directory = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrEmpty(directory))
        {
            Directory.CreateDirectory(directory);
        }

        await File.WriteAllTextAsync(fullPath, text).ConfigureAwait(false);
        CliOutput.WriteSuccess("schema", new { path = fullPath, bytes = Encoding.UTF8.GetByteCount(text) });
        CliOutput.WriteResult($"Schema written: {fullPath}");
        return 0;
    }

    /// <summary>
    /// 解析 pack 子命令参数
    /// </summary>
    /// <param name="args">pack 之后的命令行参数</param>
    /// <param name="settings">解析结果</param>
    /// <param name="error">错误消息</param>
    /// <returns>解析成功返回真，否则返回假</returns>
    private static bool TryParse(string[] args, out PackSettings settings, out string? error)
    {
        settings = new PackSettings();
        var positional = new List<string>();

        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];
            switch (argument)
            {
                case "-s" or "--source":
                    if (!TryTakeValue(args, ref index, out var source, out error))
                    {
                        return false;
                    }

                    settings.Source = source;
                    break;
                case "-o" or "--output":
                    if (!TryTakeValue(args, ref index, out var output, out error))
                    {
                        return false;
                    }

                    settings.Output = output;
                    break;
                case "-k" or "--key-file":
                    if (!TryTakeValue(args, ref index, out var key, out error))
                    {
                        return false;
                    }

                    settings.KeyPath = key;
                    break;
                case "--signer":
                    if (!TryTakeValue(args, ref index, out var signer, out error))
                    {
                        return false;
                    }

                    settings.Signer = signer;
                    break;
                case "--signed-at":
                    if (!TryTakeValue(args, ref index, out var signedAtText, out error))
                    {
                        return false;
                    }

                    if (!DateTimeOffset.TryParse(signedAtText, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out var signedAt))
                    {
                        error = $"Invalid --signed-at value: {signedAtText}. Expected an ISO 8601 timestamp such as 2026-01-01T00:00:00Z.";
                        return false;
                    }

                    settings.SignedAtUtc = signedAt.ToUniversalTime();
                    break;
                case "--signature-version":
                    if (!TryTakeValue(args, ref index, out var versionText, out error))
                    {
                        return false;
                    }

                    if (!int.TryParse(versionText, out var version) || version != IFurionPackageSignature.CurrentVersion)
                    {
                        error = $"Invalid signature version: {versionText}. Only the current version {IFurionPackageSignature.CurrentVersion} is supported; older versions cannot protect package contents.";
                        return false;
                    }

                    settings.SignatureVersion = version;
                    break;
                case "--no-symbols":
                    settings.NoSymbols = true;
                    break;
                case "--include-xml":
                    settings.IncludeXml = true;
                    break;
                case "--allow-resign":
                    settings.AllowResign = true;
                    break;
                default:
                    if (argument.StartsWith('-'))
                    {
                        error = $"Unknown argument: {argument}";
                        return false;
                    }

                    positional.Add(argument);
                    break;
            }
        }

        var nextPositional = 0;
        if (string.IsNullOrWhiteSpace(settings.Source) && nextPositional < positional.Count)
        {
            settings.Source = positional[nextPositional++];
        }

        if (string.IsNullOrWhiteSpace(settings.Output) && nextPositional < positional.Count)
        {
            settings.Output = positional[nextPositional++];
        }

        if (nextPositional < positional.Count)
        {
            error = "Unexpected positional argument(s): " + string.Join(' ', positional.Skip(nextPositional)) + ". Use --source and --output.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(settings.Source))
        {
            error = "A source staging directory is required (--source).";
            return false;
        }

        settings.Output ??= ResolveDefaultOutputPath(settings.Source);

        error = null;
        return true;
    }

    /// <summary>
    /// 计算未指定 -o 时的默认输出路径
    /// </summary>
    /// <param name="source">暂存目录</param>
    /// <returns>默认输出路径</returns>
    internal static string ResolveDefaultOutputPath(string source)
    {
        var directoryName = new DirectoryInfo(Path.GetFullPath(source)).Name;
        return Path.Combine(Environment.CurrentDirectory, directoryName + ".fpkg");
    }

    /// <summary>
    /// 读取选项的值
    /// </summary>
    /// <param name="args">参数数组</param>
    /// <param name="index">当前选项下标，读取成功后前移到值所在位置</param>
    /// <param name="value">读到的值</param>
    /// <param name="error">错误消息</param>
    /// <returns>读到值返回真，缺值返回假</returns>
    private static bool TryTakeValue(string[] args, ref int index, out string? value, out string? error)
    {
        if (index + 1 >= args.Length || args[index + 1].StartsWith('-'))
        {
            value = null;
            error = $"Argument {args[index]} requires a value.";
            return false;
        }

        index++;
        value = args[index];
        error = null;
        return true;
    }

    /// <summary>
    /// 打印 schema 子命令用法
    /// </summary>
    private static void PrintSchemaUsage()
    {
        Console.WriteLine("Usage: furion schema [file]");
        Console.WriteLine();
        Console.WriteLine("Export the plugin manifest JSON schema. Writes to stdout when the file is omitted.");
        Console.WriteLine("  -h, --help                  Print this help.");
        Console.WriteLine();
        foreach (var line in CliExitCodes.DescribeAll())
        {
            Console.WriteLine(line);
        }
    }

    /// <summary>
    /// 打印 pack 子命令用法
    /// </summary>
    private static void PrintPackUsage()
    {
        Console.WriteLine("Usage: furion pack -s|--source <dir> [-o|--output <file>] [options]");
        Console.WriteLine();
        Console.WriteLine("Options:");
        Console.WriteLine("  -s, --source <dir>          Staging directory rooted at furion-plugin.json");
        Console.WriteLine("  -o, --output <file>         Output .fpkg path; defaults to ./<dir-name>.fpkg");
        Console.WriteLine("  -k, --key-file <pem-file>   Author RSA private key PEM file (PKCS#1/PKCS#8); signs when provided");
        Console.WriteLine("      --signer <name>         Author signer name, e.g. Monk <admin@example.com>; required when signing");
        Console.WriteLine($"      --signature-version <n> Signature scheme version (default: {IFurionPackageSignature.CurrentVersion})");
        Console.WriteLine("      --signed-at <iso8601>   Fixed signing time for reproducible packages; falls back to SOURCE_DATE_EPOCH, then to the current time (not reproducible)");
        Console.WriteLine("      --no-symbols            Exclude .pdb symbol files (included by default for debugging)");
        Console.WriteLine("      --include-xml           Include .xml documentation files (excluded by default)");
        Console.WriteLine("      --allow-resign          Replace an already signed output even when the author key differs");
        Console.WriteLine("  -h, --help                  Show this help");
        Console.WriteLine();
        Console.WriteLine("Signing material is never taken from the command line directly: use --key-file,");
        Console.WriteLine("then the FURION_SIGNING_KEY_FILE env var (path), then the FURION_SIGNING_KEY env var (PEM content).");
        foreach (var line in CliExitCodes.DescribeAll())
        {
            Console.WriteLine(line);
        }
    }

    /// <summary>
    /// pack 子命令参数解析结果
    /// </summary>
    /// <remarks>
    /// 提供签名私钥时才写入签名。
    /// </remarks>
    private sealed class PackSettings
    {
        /// <summary>
        /// 暂存目录
        /// </summary>
        public string? Source { get; set; }

        /// <summary>
        /// 输出路径
        /// </summary>
        public string? Output { get; set; }

        /// <summary>
        /// 作者私钥 PEM 路径
        /// </summary>
        public string? KeyPath { get; set; }

        /// <summary>
        /// 作者署名
        /// </summary>
        public string? Signer { get; set; }

        /// <summary>
        /// 签名方案版本
        /// </summary>
        public int? SignatureVersion { get; set; }

        /// <summary>
        /// 固定签名时间
        /// </summary>
        /// <remarks>
        /// 为空时取环境变量 <c>SOURCE_DATE_EPOCH</c> 的 Unix 秒值。
        /// 未设置时取当前 UTC 时间。
        /// </remarks>
        public DateTimeOffset? SignedAtUtc { get; set; }

        /// <summary>
        /// 是否排除符号文件
        /// </summary>
        public bool NoSymbols { get; set; }

        /// <summary>
        /// 是否允许覆盖已签名产物
        /// </summary>
        public bool AllowResign { get; set; }

        /// <summary>
        /// 是否包含 XML 文档
        /// </summary>
        public bool IncludeXml { get; set; }
    }
}
