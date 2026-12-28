// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Plugins.Dependency;
using Furion.Plugins.ExternalProcess;
using Furion.Plugins.Identity;
using Furion.Plugins.Loading;
using Furion.Plugins.Storage;
using Furion.Web.Authentication;
using Microsoft.AspNetCore.Routing.Patterns;

namespace Furion.Plugins.Manifest;

/// <summary>
/// 清单字段校验与约束检查
/// </summary>
internal static partial class FurionPluginManifestParser
{
    /// <summary>
    /// 前端长期缓存路径声明上限
    /// </summary>
    private const int MaxFrontendImmutablePaths = 64;

    /// <summary>
    /// 校验插件清单字段
    /// </summary>
    /// <remarks>
    /// 集合字段或集合项为空时只报告集合错误。
    /// </remarks>
    /// <param name="manifest">插件清单</param>
    /// <returns>全部校验错误，清单合法时为空列表</returns>
    /// <exception cref="ArgumentNullException">清单为空时抛出</exception>
    internal static IReadOnlyList<string> Validate(FurionPluginManifest manifest)
    {
        ArgumentNullException.ThrowIfNull(manifest);
        var collectionErrors = ValidateCollections(manifest);
        if (collectionErrors.Count > 0)
        {
            return collectionErrors;
        }

        var errors = new List<string>();

        if (!FurionPluginIds.IsValid(manifest.Id))
        {
            errors.Add(
                $"Field 'id' is invalid: '{manifest.Id}'. Expected lowercase letters, digits and hyphens, at most {FurionPluginIds.MaxLength} characters.");
        }

        if (FurionDefaults.ReservedRouteSegments.Contains(manifest.Id ?? string.Empty, StringComparer.Ordinal))
        {
            errors.Add(
                $"Field 'id' is reserved: '{manifest.Id}' collides with a brain-owned route segment under '{FurionDefaults.RoutePrefix}'.");
        }

        if (FurionPluginIds.IsReservedDataDirectoryName(manifest.Id))
        {
            errors.Add(
                $"Field 'id' is reserved: '{manifest.Id}' collides with a brain-owned data directory name.");
        }

        if (manifest.IsSystem &&
            !(manifest.Id ?? string.Empty).StartsWith(FurionDefaults.OfficialIdPrefix, StringComparison.Ordinal))
        {
            errors.Add(
                $"Field 'system' can only be true for plugins whose id starts with '{FurionDefaults.OfficialIdPrefix}'.");
        }

        if (string.IsNullOrWhiteSpace(manifest.Name))
        {
            errors.Add("Field 'name' is required.");
        }

        if (!FurionSemanticVersion.TryParse(manifest.Version, out _))
        {
            errors.Add($"Field 'version' is not a valid version: '{manifest.Version}'.");
        }

        if (!Enum.IsDefined(manifest.Shape) || manifest.Shape is FurionPluginShape.Unknown)
        {
            errors.Add($"Field 'shape' has an unknown value: '{(int)manifest.Shape}'.");
        }

        if (!Enum.IsDefined(manifest.MountAt) || manifest.MountAt is FurionPluginMountSlot.Unknown)
        {
            errors.Add($"Field 'mountAt' has an unknown value: '{(int)manifest.MountAt}'.");
        }

        if (manifest.TargetFurionVersion is not null &&
            !FurionPluginHostVersion.TryParse(manifest.TargetFurionVersion, out _))
        {
            errors.Add(
                $"Field 'targetFurionVersion' is invalid: '{manifest.TargetFurionVersion}'. Expected a major version such as '6' or '6.0'.");
        }

        foreach (var dependency in manifest.Dependencies)
        {
            if (dependency is { IsObjectForm: true, Id: FurionDefaults.BrainId })
            {
                errors.Add("Brain dependency must use the string form; options are meaningless for the brain.");
            }
        }

        foreach (var (packageId, version) in manifest.NuGetPackages)
        {
            if (string.IsNullOrWhiteSpace(packageId) || !NugetPackageIdSyntax().IsMatch(packageId))
            {
                errors.Add($"nugetPackages key is not a valid package identifier: '{packageId}'.");
            }
            else if (string.IsNullOrWhiteSpace(version) || !NugetPackageVersionSyntax().IsMatch(version))
            {
                errors.Add($"nugetPackages version for '{packageId}' is not an exact version: '{version}'.");
            }
        }

        var routeKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var route in manifest.Endpoints)
        {
            if (!s_httpMethods.Contains(route.Method))
            {
                errors.Add($"Endpoint '{route.Path}' has unsupported HTTP method '{route.Method}'.");
            }

            if (string.IsNullOrWhiteSpace(route.Path))
            {
                errors.Add("Endpoint path is required.");
            }
            else if (!route.Path.StartsWith('/'))
            {
                errors.Add($"Endpoint path '{route.Path}' must start with '/'.");
            }
            else if (!IsValidRouteTemplate(route.Path))
            {
                errors.Add($"Endpoint path '{route.Path}' is not a valid route template.");
            }

            if (!string.IsNullOrWhiteSpace(route.Path) && !routeKeys.Add(route.Method + " " + route.Path))
            {
                errors.Add($"Duplicate endpoint '{route.Method} {route.Path}'.");
            }

            var declarations = 0;
            if (!string.IsNullOrWhiteSpace(route.Handler))
            {
                declarations++;
                if (!IsEndpointHandlerSyntax(route.Handler))
                {
                    errors.Add($"Endpoint handler '{route.Handler}' must use 'Namespace.Type:StaticMethod' syntax.");
                }
            }

            if (route.File is not null)
            {
                declarations++;
                if (route.File.Length == 0)
                {
                    errors.Add($"Endpoint '{route.Method} {route.Path}' has empty 'file'.");
                }
                else if (!FurionPluginPaths.IsSafeRelativePath(route.File))
                {
                    errors.Add(
                        $"Endpoint '{route.Method} {route.Path}' file must be a relative path without '..' segments.");
                }
            }

            if (route.Text is not null)
            {
                declarations++;
            }

            if (declarations == 0)
            {
                errors.Add($"Endpoint '{route.Method} {route.Path}' requires one of handler, file or text.");
            }
            else if (declarations > 1)
            {
                errors.Add(
                    $"Endpoint '{route.Method} {route.Path}' must declare exactly one of handler, file or text.");
            }

            if (!string.IsNullOrEmpty(route.ContentType) && route.Text is null)
            {
                errors.Add($"Endpoint '{route.Method} {route.Path}' contentType is only available for text endpoints.");
            }

            if (route.Permission is { Length: > 0 } && string.IsNullOrWhiteSpace(route.Permission))
            {
                errors.Add(
                    $"Endpoint '{route.Method} {route.Path}' permission must not contain only whitespace; omit the field or use an empty string to require login without a permission code.");
            }

            if (route.Integrity is not null &&
                !string.Equals(route.Integrity, "hmac-sha256", StringComparison.OrdinalIgnoreCase))
            {
                errors.Add(
                    $"Endpoint '{route.Method} {route.Path}' has unsupported integrity scheme '{route.Integrity}'.");
            }

            if (route.Anonymous == true && !string.IsNullOrEmpty(route.Permission))
            {
                errors.Add($"Endpoint '{route.Method} {route.Path}' cannot declare both 'anonymous' and 'permission'.");
            }

            if (route is { Anonymous: true, Integrity: not null })
            {
                errors.Add(
                    $"Endpoint '{route.Method} {route.Path}' cannot declare both 'anonymous' and 'integrity'; request integrity requires an authenticated caller as its signing key.");
            }

            foreach (var caller in route.InteropCallers)
            {
                if (!FurionPluginIds.IsValid(caller))
                {
                    errors.Add(
                        $"Endpoint '{route.Method} {route.Path}' has invalid interop caller '{caller}'. Expected lowercase letters, digits and hyphens.");
                }
            }

            if (route.InteropCallers.Distinct(StringComparer.Ordinal).Count() != route.InteropCallers.Count)
            {
                errors.Add($"Endpoint '{route.Method} {route.Path}' declares duplicate interop callers.");
            }

            var interopScoped = route.InteropOnly || route.InteropCallers.Count > 0;
            if (route.Anonymous is null && string.IsNullOrWhiteSpace(route.Permission) && !interopScoped)
            {
                errors.Add(
                    $"Endpoint '{route.Method} {route.Path}' must declare 'anonymous' (true or false), 'permission', 'interopOnly' or 'interopCallers'; the authorization intent is no longer implicit.");
            }

            if (interopScoped && route.Anonymous == true)
            {
                errors.Add(
                    $"Endpoint '{route.Method} {route.Path}' cannot combine the interop-only surface with 'anonymous'; a verified interop caller is mandatory there.");
            }

            if (interopScoped && !string.IsNullOrEmpty(route.Permission))
            {
                errors.Add(
                    $"Endpoint '{route.Method} {route.Path}' cannot combine the interop-only surface with 'permission'; the handler authorizes the verified caller instead.");
            }

            if (interopScoped && route.Integrity is not null)
            {
                errors.Add(
                    $"Endpoint '{route.Method} {route.Path}' cannot combine the interop-only surface with 'integrity'; interop callers sign with the host interop key instead of a Bearer token.");
            }

            foreach (var realm in route.Realms)
            {
                if (!IsValidRealm(realm))
                {
                    errors.Add(
                        $"Endpoint '{route.Method} {route.Path}' has invalid realm '{realm}'. Expected 'host', 'self', '*', or a plugin id.");
                }
            }

            if (route.Realms.Distinct(StringComparer.Ordinal).Count() != route.Realms.Count)
            {
                errors.Add($"Endpoint '{route.Method} {route.Path}' declares duplicate realms.");
            }

            if (route.Realms.Count > 0 && route.Anonymous == true)
            {
                errors.Add(
                    $"Endpoint '{route.Method} {route.Path}' cannot combine 'realms' with 'anonymous'; anonymous endpoints do not accept tokens.");
            }

            if (route.Realms.Count > 0 && interopScoped)
            {
                errors.Add(
                    $"Endpoint '{route.Method} {route.Path}' cannot combine 'realms' with the interop-only surface; interop callers are not bearer tokens.");
            }
        }

        if (manifest.Shape is FurionPluginShape.Frontend && manifest.Endpoints.Count > 0)
        {
            errors.Add(
                "Frontend plugins (shape: frontend) cannot declare endpoints; endpoints require a runtime assembly.");
        }

        if (manifest.Shape is FurionPluginShape.Frontend && manifest.Frontend is null)
        {
            errors.Add("Frontend plugins (shape: frontend) must declare the 'frontend' section.");
        }

        static bool IsValidRealm(string realm) =>
            realm is FurionRealmAttribute.Host or FurionRealmAttribute.Self or FurionRealmAttribute.Any
            || FurionPluginIds.IsValid(realm);

        static bool IsValidRouteTemplate(string path)
        {
            try
            {
                _ = RoutePatternFactory.Parse(path);
                return true;
            }
            catch (RoutePatternException)
            {
                return false;
            }
        }

        if (manifest.Shape is FurionPluginShape.Frontend && !string.IsNullOrWhiteSpace(manifest.Entry))
        {
            errors.Add(
                "Frontend plugins (shape: frontend) cannot declare 'entry'; the entry belongs to a runtime assembly.");
        }

        if (manifest.Shape is FurionPluginShape.InProcess && string.IsNullOrWhiteSpace(manifest.Entry))
        {
            errors.Add(
                "In-process plugins must declare 'entry'; an entry assembly is required when runtime is true and no process is declared.");
        }

        if (manifest.Shape is FurionPluginShape.Process && manifest.Process is null)
        {
            errors.Add("Process plugins (shape: process) must declare the 'process' section.");
        }

        if (manifest.MountAt is FurionPluginMountSlot.Fixed && manifest.Shape is not FurionPluginShape.Process)
        {
            errors.Add(
                "Only external-process plugins can declare mountAt 'fixed'; the fixed prefix is reserved for process ingress.");
        }

        if (manifest.Process is not null)
        {
            if (manifest.Shape is not FurionPluginShape.Process)
            {
                errors.Add(
                    "External-process plugins must declare shape: process; the process declaration belongs to a running application.");
            }

            if (!string.IsNullOrWhiteSpace(manifest.Entry))
            {
                errors.Add(
                    "External-process plugins cannot declare 'entry'; the entry belongs to an in-process assembly.");
            }

            if (manifest.Endpoints.Count > 0)
            {
                errors.Add(
                    "External-process plugins cannot declare endpoints; host-side endpoints require an in-process assembly.");
            }

            if (manifest.Frontend is not null)
            {
                errors.Add(
                    "External-process plugins cannot declare frontend; the process serves its own static files through the host reverse proxy.");
            }

            if (manifest.Process.PreservePath && manifest.MountAt is not FurionPluginMountSlot.Plugin)
            {
                errors.Add("Process 'preservePath' is only supported when mountAt is 'plugin'.");
            }

            if (manifest.Process.Command.Count == 0 || manifest.Process.Command.Any(string.IsNullOrWhiteSpace))
            {
                errors.Add(
                    "Process 'command' is required for external-process plugins and every item must be non-empty.");
            }

            if (manifest.Process.Command.Count > 0 && !IsRunnableExecutable(manifest.Process.Command[0]))
            {
                errors.Add(
                    $"Process executable '{manifest.Process.Command[0]}' must be a path inside the package or a supported runtime host (dotnet, node, nodejs).");
            }

            if (manifest.Process.WorkingDirectory is not null &&
                !FurionPluginPaths.IsSafeRelativePath(manifest.Process.WorkingDirectory))
            {
                errors.Add("Process 'workingDirectory' must be a safe relative path inside the package.");
            }

            if (manifest.Process.StartupTimeoutSeconds <= 0)
            {
                errors.Add("Process 'startupTimeoutSeconds' must be positive.");
            }

            if (manifest.Process.ShutdownTimeoutSeconds <= 0)
            {
                errors.Add("Process 'shutdownTimeoutSeconds' must be positive.");
            }

            if (manifest.Process.OutputBytesLimit <= 0)
            {
                errors.Add("Process 'outputBytesLimit' must be positive.");
            }

            var eventNames = new HashSet<string>(StringComparer.Ordinal);
            foreach (var eventName in manifest.Process.Events)
            {
                if (!string.Equals(eventName, "*", StringComparison.Ordinal) && !EventNameSyntax().IsMatch(eventName))
                {
                    errors.Add($"Process event '{eventName}' must be an event type name or '*'.");
                }

                if (!eventNames.Add(eventName))
                {
                    errors.Add($"Duplicate process event name '{eventName}'.");
                }
            }

            if (manifest.Process.Health is not null && manifest.Process.Health.IntervalSeconds <= 0)
            {
                errors.Add("Process health 'intervalSeconds' must be positive.");
            }

            if (manifest.Process.Health is not null && manifest.Process.Health.InitialDelaySeconds < 0)
            {
                errors.Add("Process health 'initialDelaySeconds' must not be negative.");
            }

            if (manifest.Process.Health is not null && !IsSafeProcessPath(manifest.Process.Health.Path))
            {
                errors.Add(
                    "Process health 'path' must be an absolute path such as '/healthz' without an external host.");
            }

            var portNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var port in manifest.Process.Ports)
            {
                if (string.IsNullOrWhiteSpace(port.Name))
                {
                    errors.Add("Process port 'as' must be non-empty.");
                }
                else if (!IsValidPortName(port.Name))
                {
                    errors.Add(
                        $"Process port name '{port.Name}' must start with a letter or underscore and contain only letters, digits and underscores; it becomes an environment variable name.");
                }
                else if (port.Name.StartsWith("FURION_", StringComparison.OrdinalIgnoreCase))
                {
                    errors.Add(
                        $"Process port name '{port.Name}' uses the framework-reserved FURION_ prefix and cannot be used as a port variable.");
                }
                else if (s_reservedPortNames.Contains(port.Name))
                {
                    errors.Add(
                        $"Process port name '{port.Name}' is reserved by the host environment and cannot be used as a port variable.");
                }
                else if (!portNames.Add(port.Name))
                {
                    errors.Add($"Duplicate process port name '{port.Name}'.");
                }
            }

            if (portNames.Count == 0)
            {
                portNames.Add(FurionPluginProcessDefaults.MainPortName);
            }

            if (!portNames.Contains(FurionPluginProcessDefaults.MainPortName))
            {
                errors.Add(
                    $"Process ports must include '{FurionPluginProcessDefaults.MainPortName}'; it is the reverse-proxy entry port.");
            }

            if (manifest.Process.Health is not null && !string.IsNullOrWhiteSpace(manifest.Process.Health.Port) &&
                !portNames.Contains(manifest.Process.Health.Port))
            {
                errors.Add($"Process health port '{manifest.Process.Health.Port}' must be one of the declared ports.");
            }

            if (manifest.Process.Shutdown is not null && !IsSafeProcessPath(manifest.Process.Shutdown.Path))
            {
                errors.Add(
                    "Process shutdown 'path' must be an absolute path such as '/shutdown' without an external host.");
            }

            if (manifest.Process.Shutdown is not null
                && (!s_httpMethods.Contains(manifest.Process.Shutdown.Method)
                    || !string.Equals(manifest.Process.Shutdown.Method,
                        manifest.Process.Shutdown.Method.ToUpperInvariant(), StringComparison.Ordinal)))
            {
                errors.Add("Process shutdown 'method' must be an uppercase HTTP method such as POST.");
            }
        }

        if (!string.IsNullOrWhiteSpace(manifest.Repository) &&
            (!Uri.TryCreate(manifest.Repository, UriKind.Absolute, out var repositoryUri) ||
             (repositoryUri.Scheme != Uri.UriSchemeHttp && repositoryUri.Scheme != Uri.UriSchemeHttps)))
        {
            errors.Add("Field 'repository' must be an absolute HTTP or HTTPS URL.");
        }

        if (!string.IsNullOrWhiteSpace(manifest.Homepage) &&
            (!Uri.TryCreate(manifest.Homepage, UriKind.Absolute, out var homepageUri) ||
             (homepageUri.Scheme != Uri.UriSchemeHttp && homepageUri.Scheme != Uri.UriSchemeHttps)))
        {
            errors.Add("Field 'homepage' must be an absolute HTTP or HTTPS URL.");
        }

        if (!string.IsNullOrWhiteSpace(manifest.Icon) && !FurionPluginPaths.IsSafeRelativePath(manifest.Icon))
        {
            errors.Add("Field 'icon' must be a relative path without '..' segments, such as 'assets/icon.svg'.");
        }

        if (manifest.Contact is not null)
        {
            if (string.IsNullOrWhiteSpace(manifest.Contact.Email) && string.IsNullOrWhiteSpace(manifest.Contact.Url))
            {
                errors.Add("Contact requires at least one of 'email' or 'url'.");
            }

            if (!string.IsNullOrWhiteSpace(manifest.Contact.Email) &&
                !ContactEmailSyntax().IsMatch(manifest.Contact.Email))
            {
                errors.Add($"Field 'contact.email' is invalid: '{manifest.Contact.Email}'.");
            }

            if (!string.IsNullOrWhiteSpace(manifest.Contact.Url) &&
                (!Uri.TryCreate(manifest.Contact.Url, UriKind.Absolute, out var contactUri) ||
                 (contactUri.Scheme != Uri.UriSchemeHttp && contactUri.Scheme != Uri.UriSchemeHttps)))
            {
                errors.Add("Field 'contact.url' must be an absolute HTTP or HTTPS URL.");
            }
        }

        if (manifest.PackageSha256 is not null && !IsHex64(manifest.PackageSha256))
        {
            errors.Add("'packageSha256' must be a 64-character hexadecimal string.");
        }

        if (manifest.Signature is not null)
        {
            if (!string.Equals(manifest.Signature.Algorithm, IFurionPackageSignature.AlgorithmName,
                    StringComparison.Ordinal))
            {
                errors.Add($"Signature 'algorithm' must be '{IFurionPackageSignature.AlgorithmName}'.");
            }

            if (manifest.Signature.Version != IFurionPackageSignature.CurrentVersion)
            {
                errors.Add(
                    $"Signature 'version' must be {IFurionPackageSignature.CurrentVersion}; older signature schemes are not accepted.");
            }

            if (manifest.Signature.SignedAtUtc.Offset != TimeSpan.Zero)
            {
                errors.Add("Signature 'signedAtUtc' must use the UTC offset Z.");
            }

            if (!IsHex64(manifest.Signature.Fingerprint))
            {
                errors.Add("Signature 'fingerprint' must be a 64-character hexadecimal string.");
            }

            if (!IsHex64(manifest.PackageSha256))
            {
                errors.Add("Signature requires 'packageSha256' to be a 64-character hexadecimal string.");
            }

            if (string.IsNullOrWhiteSpace(manifest.Signature.Signer))
            {
                errors.Add("Signature 'signer' is required.");
            }

            if (!IsValidBase64(manifest.Signature.PublicKey))
            {
                errors.Add("Signature 'publicKey' must be a valid Base64 string.");
            }

            if (!IsValidBase64(manifest.Signature.Value))
            {
                errors.Add("Signature 'value' must be a valid Base64 string.");
            }
        }

        if (manifest.Frontend is not null)
        {
            if (string.IsNullOrWhiteSpace(manifest.Frontend.Path))
            {
                errors.Add("Frontend 'path' is required.");
            }
            else if (!FurionPluginPaths.IsSafeRelativePath(manifest.Frontend.Path))
            {
                errors.Add(
                    "Frontend 'path' must be a relative path to a subdirectory such as 'wwwroot'; the plugin install root and '..' segments are not allowed.");
            }

            if (string.IsNullOrWhiteSpace(manifest.Frontend.Entry))
            {
                errors.Add("Frontend 'entry' is required.");
            }
            else if (!FurionPluginPaths.IsSafeRelativePath(manifest.Frontend.Entry))
            {
                errors.Add("Frontend 'entry' must be a relative path without '..' segments.");
            }

            if (!string.IsNullOrEmpty(manifest.Frontend.BasePath) &&
                !FurionPluginPaths.IsSafeRelativePath(manifest.Frontend.BasePath))
            {
                errors.Add("Frontend 'basePath' must be a relative path without '..' segments.");
            }

            if (!string.IsNullOrEmpty(manifest.Frontend.CachePolicy)
                && manifest.Frontend.CachePolicy is not (FurionPluginFrontend.DefaultCachePolicy or FurionPluginFrontend.NoStoreCachePolicy))
            {
                errors.Add("Frontend 'cachePolicy' must be either 'default' or 'no-store'.");
            }

            if (manifest.Frontend.ImmutablePaths.Count > MaxFrontendImmutablePaths)
            {
                errors.Add(
                    $"Frontend 'immutablePaths' has {manifest.Frontend.ImmutablePaths.Count} entries, at most {MaxFrontendImmutablePaths} are allowed.");
            }

            var immutablePaths = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var immutablePath in manifest.Frontend.ImmutablePaths)
            {
                if (string.IsNullOrWhiteSpace(immutablePath)
                    || immutablePath.Contains('\\')
                    || immutablePath.Contains('#')
                    || !FurionPluginPaths.IsSafeRelativePath(immutablePath))
                {
                    errors.Add(
                        "Frontend 'immutablePaths' entries must be relative paths without leading slashes, backslashes, or '..' segments.");
                    continue;
                }

                if (!immutablePaths.Add(immutablePath))
                {
                    errors.Add($"Duplicate frontend immutable path '{immutablePath}'.");
                }
            }
        }

        if (!string.IsNullOrWhiteSpace(manifest.Home))
        {
            var home = manifest.Home.Trim();
            var homeBody = home.TrimStart('/');
            if (manifest.MountAt is not FurionPluginMountSlot.Plugin)
            {
                errors.Add(
                    "Home is only supported while mountAt is 'plugin'; the root, admin and fixed slots own their address themselves.");
            }
            else if (home.Length > 512)
            {
                errors.Add("Home must be at most 512 characters.");
            }
            else if (home.Contains('?') || home.Contains('#'))
            {
                errors.Add("Home must be a plain path without a query string or fragment.");
            }
            else if (home.StartsWith("//", StringComparison.Ordinal))
            {
                errors.Add("Home must not start with '//'.");
            }
            else if (homeBody.Length == 0)
            {
                errors.Add(
                    "Home must point at a path inside the plugin; the plugin root itself would redirect to itself.");
            }
            else if (!FurionPluginPaths.IsSafeUrlPath(homeBody))
            {
                errors.Add(
                    "Home must be a plugin-relative URL path without '..' segments or an absolute address, such as '/monitor'.");
            }
            else if (home.IndexOfAny(['{', '}', '\\']) >= 0 || home.Any(char.IsWhiteSpace))
            {
                errors.Add("Home must be a plain URL path without braces, backslashes or whitespace.");
            }
        }

        switch (manifest.MountAt)
        {
            case FurionPluginMountSlot.Root
                when manifest.Frontend is null && manifest.Shape is not FurionPluginShape.Process:
                errors.Add(
                    "Plugins that declare mountAt 'root' require a 'frontend' declaration unless they are process plugins.");
                break;
            case FurionPluginMountSlot.Admin
                when manifest.Frontend is null && manifest.Shape is not FurionPluginShape.Process:
                errors.Add(
                    "Plugins that declare mountAt 'admin' require a 'frontend' declaration unless they are process plugins.");
                break;
        }

        if (!string.IsNullOrWhiteSpace(manifest.Entry) && !FurionPluginPaths.IsSafeRelativePath(manifest.Entry))
        {
            errors.Add("Entry must be a relative path without '..' segments.");
        }

        var targetFrameworks = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var targetFramework in manifest.TargetFrameworks)
        {
            if (string.IsNullOrWhiteSpace(targetFramework))
            {
                errors.Add("TargetFrameworks entry is required.");
            }
            else if (!FurionPluginTargetFramework.TryParse(targetFramework, out _))
            {
                errors.Add(
                    $"TargetFrameworks entry is not a valid target framework directory name: '{targetFramework}'.");
            }
            else if (!targetFrameworks.Add(targetFramework))
            {
                errors.Add($"Duplicate target framework '{targetFramework}'.");
            }
        }

        foreach (var contract in manifest.SharedContracts)
        {
            if (string.IsNullOrWhiteSpace(contract))
            {
                errors.Add("sharedContracts entry is required.");
            }
            else if (!FurionContractNames.IsValid(contract))
            {
                errors.Add($"Contracts entry is not a valid assembly simple name: '{contract}'.");
            }
            else if (FurionHostAssemblyNames.IsHostProvided(contract))
            {
                errors.Add(
                    $"sharedContracts entry '{contract}' is provided by the host or the shared framework and cannot be a plugin shared contract.");
            }
        }

        ValidateHostAssemblies(manifest, errors);

        if (manifest.AdministrationContracts.Count > FurionDefaults.MaxManifestAdministrationContracts)
        {
            errors.Add(
                $"Field 'administrationContracts' has {manifest.AdministrationContracts.Count} entries, at most {FurionDefaults.MaxManifestAdministrationContracts} are allowed.");
        }

        foreach (var contract in manifest.AdministrationContracts)
        {
            if (string.IsNullOrWhiteSpace(contract))
            {
                errors.Add("administrationContracts entry is required.");
            }
            else if (!IsValidTypeName(contract))
            {
                errors.Add($"administrationContracts entry is not a valid type full name: '{contract}'.");
            }
        }

        if (manifest.Extensions is { } extensions)
        {
            var extensionsTotalBytes = 0;
            foreach (var entry in extensions)
            {
                if (!ExtensionKeySyntax().IsMatch(entry.Key))
                {
                    errors.Add(
                        $"Field 'extensions' has an invalid key '{entry.Key}': use a dotted namespace key such as 'com.acme.category'.");
                }

                var valueBytes = Encoding.UTF8.GetByteCount(entry.Value.GetRawText());
                if (valueBytes > FurionDefaults.MaxManifestExtensionValueBytes)
                {
                    errors.Add(
                        $"Field 'extensions' value for key '{entry.Key}' exceeds {FurionDefaults.MaxManifestExtensionValueBytes} bytes.");
                }

                extensionsTotalBytes += valueBytes;
            }

            if (extensions.Count > FurionDefaults.MaxManifestExtensionEntries)
            {
                errors.Add(
                    $"Field 'extensions' has {extensions.Count} entries, at most {FurionDefaults.MaxManifestExtensionEntries} are allowed.");
            }

            if (extensionsTotalBytes > FurionDefaults.MaxManifestExtensionsTotalBytes)
            {
                errors.Add(
                    $"Field 'extensions' exceeds {FurionDefaults.MaxManifestExtensionsTotalBytes} bytes in total.");
            }
        }

        if (manifest.Licensing is not null && string.IsNullOrWhiteSpace(manifest.License))
        {
            errors.Add(
                "Field 'licensing' requires 'license' to be declared; a plugin that declares commercial licensing terms must state its code license.");
        }

        ValidateTags(manifest, errors);

        return errors;
    }

    /// <summary>
    /// 校验插件标签声明
    /// </summary>
    /// <param name="manifest">插件清单</param>
    /// <param name="errors">错误清单</param>
    private static void ValidateTags(FurionPluginManifest manifest, List<string> errors)
    {
        if (manifest.Tags.Count > FurionDefaults.MaxManifestTags)
        {
            errors.Add(
                $"Field 'tags' has {manifest.Tags.Count} entries, at most {FurionDefaults.MaxManifestTags} are allowed.");
        }

        var declared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var tag in manifest.Tags)
        {
            if (string.IsNullOrWhiteSpace(tag))
            {
                errors.Add("tags entry is required.");
                continue;
            }

            if (tag.Length > FurionDefaults.MaxManifestTagLength)
            {
                errors.Add(
                    $"tags entry '{tag}' exceeds {FurionDefaults.MaxManifestTagLength} characters.");
            }

            if (!string.Equals(tag, tag.Trim(), StringComparison.Ordinal))
            {
                errors.Add($"tags entry '{tag}' must not have leading or trailing whitespace.");
            }

            if (!declared.Add(tag))
            {
                errors.Add($"Duplicate tag '{tag}'.");
            }
        }
    }

    /// <summary>
    /// 校验宿主提供程序集声明
    /// </summary>
    /// <param name="manifest">插件清单</param>
    /// <param name="errors">错误清单</param>
    private static void ValidateHostAssemblies(FurionPluginManifest manifest, List<string> errors)
    {
        if (manifest.HostAssemblies.Count == 0)
        {
            return;
        }

        if (manifest.Shape is not FurionPluginShape.InProcess)
        {
            errors.Add(
                "Only in-process plugins can declare 'hostAssemblies'; process and frontend plugins cannot share host assemblies.");
        }

        var sharedContracts = manifest.SharedContracts.ToHashSet(StringComparer.OrdinalIgnoreCase);
        var entryAssembly = string.IsNullOrWhiteSpace(manifest.Entry)
            ? null
            : Path.GetFileNameWithoutExtension(manifest.Entry.Replace('\\', '/'));
        var declared = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var assembly in manifest.HostAssemblies)
        {
            if (string.IsNullOrWhiteSpace(assembly))
            {
                errors.Add("hostAssemblies entry is required.");
                continue;
            }

            var simpleName = FurionContractNames.TrimDllExtension(assembly);
            if (!FurionContractNames.IsValid(simpleName))
            {
                errors.Add($"hostAssemblies entry is not a valid assembly simple name: '{assembly}'.");
            }
            else if (!declared.Add(simpleName))
            {
                errors.Add($"Duplicate host assembly '{assembly}'.");
            }
            else if (sharedContracts.Contains(simpleName))
            {
                errors.Add(
                    $"hostAssemblies entry '{assembly}' is also declared in sharedContracts; an assembly cannot be both host-provided and a shared contract.");
            }
            else if (entryAssembly is not null && string.Equals(entryAssembly, simpleName, StringComparison.OrdinalIgnoreCase))
            {
                errors.Add(
                    $"hostAssemblies entry '{assembly}' is the plugin entry assembly and cannot be host-provided.");
            }
        }
    }

    /// <summary>
    /// 判断是否 64 位十六进制字符串
    /// </summary>
    /// <param name="value">待校验值</param>
    /// <returns>是 64 位十六进制字符串时返回真</returns>
    private static bool IsHex64(string? value) => value is { Length: 64 } && value.All(Uri.IsHexDigit);

    /// <summary>
    /// 判断是否合法 Base64 字符串
    /// </summary>
    /// <param name="value">待校验值</param>
    /// <returns>是合法 Base64 字符串时返回真</returns>
    private static bool IsValidBase64(string? value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return false;
        }

        try
        {
            _ = Convert.FromBase64String(value);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    /// <summary>
    /// 判断端点处理器是否写成类型名加静态方法名
    /// </summary>
    /// <param name="handler">处理器声明</param>
    /// <returns>格式合法返回真</returns>
    private static bool IsEndpointHandlerSyntax(string handler)
    {
        var separator = handler.IndexOf(':', StringComparison.Ordinal);
        if (separator <= 0 || separator == handler.Length - 1 || handler.IndexOf(':', separator + 1) >= 0)
        {
            return false;
        }

        var typeName = handler[..separator];
        var methodName = handler[(separator + 1)..];
        return typeName.IndexOf(' ') < 0
               && methodName.IndexOf(' ') < 0
               && methodName.IndexOf('.') < 0
               && methodName.IndexOf(',') < 0;
    }

    /// <summary>
    /// 判断进程探针或停止钩子路径是否安全
    /// </summary>
    /// <remarks>
    /// 只接受以斜杠开头的进程内相对地址，拒绝外部主机与父级穿越。
    /// </remarks>
    /// <param name="path">路径</param>
    /// <returns>安全返回真</returns>
    private static bool IsSafeProcessPath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !path.StartsWith('/'))
        {
            return false;
        }

        return path.Length == 1 || FurionPluginPaths.IsSafeUrlPath(path[1..]);
    }

    /// <summary>
    /// 判断端口名是否可作子进程环境变量名
    /// </summary>
    /// <param name="name">端口名</param>
    /// <returns>合法返回真</returns>
    private static bool IsValidPortName(string name)
    {
        if (name.Length == 0 || (!char.IsAsciiLetter(name[0]) && name[0] != '_'))
        {
            return false;
        }

        foreach (var character in name)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character != '_')
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// 判断进程命令首项是否可执行
    /// </summary>
    /// <remarks>
    /// 只放行包内相对路径或运行时宿主命令 dotnet、node、nodejs。
    /// </remarks>
    /// <param name="command">命令首项</param>
    /// <returns>可执行时返回真</returns>
    private static bool IsRunnableExecutable(string command) =>
        FurionPluginPaths.IsRuntimeHostCommand(command)
        || FurionPluginPaths.IsSafeCommandPath(command);
}
