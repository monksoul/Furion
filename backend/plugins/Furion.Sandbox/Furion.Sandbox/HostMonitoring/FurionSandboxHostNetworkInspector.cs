// 版权归百小僧及百签科技（广东）有限公司所有。
//
// 此源代码遵循位于源代码树根目录中的 LICENSE 文件的许可证。

using Furion.Sandbox.Models;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Furion.Sandbox.HostMonitoring;

/// <summary>
/// 宿主本机网络地址读取器
/// </summary>
/// <remarks>
/// 只返回已启用网络接口上的单播地址。
/// 环回、链路本地与组播地址不列出。
/// </remarks>
internal static class FurionSandboxHostNetworkInspector
{
    /// <summary>
    /// 读取本机网络地址
    /// </summary>
    /// <returns>本机地址列表，读取失败时为空数组</returns>
    internal static IReadOnlyList<FurionSandboxHostLocalAddressRow> ReadLocalAddresses()
    {
        try
        {
            var rows = new List<FurionSandboxHostLocalAddressRow>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var networkInterface in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (networkInterface.OperationalStatus != OperationalStatus.Up
                    || networkInterface.NetworkInterfaceType == NetworkInterfaceType.Loopback)
                {
                    continue;
                }

                try
                {
                    foreach (var unicast in networkInterface.GetIPProperties().UnicastAddresses)
                    {
                        var address = unicast.Address;
                        if (!IsDisplayableAddress(address))
                        {
                            continue;
                        }

                        var text = address.ToString();
                        if (!seen.Add(text))
                        {
                            continue;
                        }

                        rows.Add(new FurionSandboxHostLocalAddressRow(
                            text,
                            address.AddressFamily == AddressFamily.InterNetwork ? "IPv4" : "IPv6",
                            networkInterface.Name,
                            false));
                    }
                }
                catch (Exception exception) when (FurionSandboxHostProbeFailures.IsRecoverable(exception))
                {
                    _ = exception;
                }
            }

            return rows
                .OrderBy(static row => row.Family == "IPv4" ? 0 : 1)
                .ThenBy(static row => row.Address, StringComparer.Ordinal)
                .ToArray();
        }
        catch (Exception exception) when (FurionSandboxHostProbeFailures.IsRecoverable(exception))
        {
            return [];
        }
    }

    /// <summary>
    /// 判断地址是否可以展示为本机地址
    /// </summary>
    /// <param name="address">IP 地址</param>
    /// <returns>可以展示时返回真</returns>
    internal static bool IsDisplayableAddress(IPAddress address)
    {
        if (IPAddress.IsLoopback(address) || address.Equals(IPAddress.Any) || address.Equals(IPAddress.IPv6Any))
        {
            return false;
        }

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var bytes = address.GetAddressBytes();
            if (bytes.Length != 4 || (bytes[0] == 169 && bytes[1] == 254) || (bytes[0] >= 224 && bytes[0] <= 239))
            {
                return false;
            }

            return true;
        }

        return address.AddressFamily == AddressFamily.InterNetworkV6
            && !address.IsIPv6LinkLocal
            && !address.IsIPv6Multicast;
    }
}
