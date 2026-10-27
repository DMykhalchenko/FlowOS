// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Sockets;

namespace FlowOS.Modules.Notifications.Domain.ValueObjects;

// WHERE A WEB-PUSH ENDPOINT MAY POINT (#8653, AUD-NOTI-003).
//
// A push endpoint is a URL a person hands the server and the server later POSTs to, so an endpoint that names the server's own network
// (loopback, a private range, the cloud metadata address) turns the push sender into a blind probe of it. This is the ONE definition of "a
// public address": the registration check (PushSubscription) and the connection check (the sender's ConnectCallback) both call it, so the two
// cannot disagree about what is public.
public static class PushEndpointPolicy
{
    // Names that mean "this machine / this network" whatever they resolve to. A name with no dot at all is a LAN short name for the same reason.
    private static readonly string[] InternalSuffixes = [".localhost", ".local", ".localdomain", ".internal", ".intranet", ".lan", ".home.arpa"];

    public static bool IsAcceptableEndpoint(string? endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint) || !Uri.TryCreate(endpoint, UriKind.Absolute, out var uri))
            return false;

        if (uri.Scheme != Uri.UriSchemeHttps || uri.UserInfo.Length > 0)
            return false;

        var host = uri.DnsSafeHost.TrimEnd('.');
        if (host.Length == 0)
            return false;

        if (IPAddress.TryParse(host, out var literal))
            return IsPublicAddress(literal);

        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || !host.Contains('.'))
            return false;

        foreach (var suffix in InternalSuffixes)
        {
            if (host.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
                return false;
        }

        // A top-level label is never numeric: "2130706433" / "0x7f.1" are IPv4 literals in a shorthand a resolver may still expand.
        var topLabel = host[(host.LastIndexOf('.') + 1)..];
        return !topLabel.All(char.IsAsciiDigit) && !topLabel.StartsWith("0x", StringComparison.OrdinalIgnoreCase);
    }

    public static bool IsPublicAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();

        var b = address.GetAddressBytes();
        return address.AddressFamily switch
        {
            AddressFamily.InterNetwork => IsPublicV4(b),
            AddressFamily.InterNetworkV6 => IsPublicV6(b),
            _ => false,
        };
    }

    private static bool IsPublicV4(byte[] b) => !(
        b[0] == 0                                          // 0.0.0.0/8 "this network"
        || b[0] == 10                                      // 10/8
        || (b[0] == 100 && b[1] is >= 64 and <= 127)       // 100.64/10 carrier-grade NAT
        || b[0] == 127                                     // loopback
        || (b[0] == 169 && b[1] == 254)                    // link-local, incl. the metadata address
        || (b[0] == 172 && b[1] is >= 16 and <= 31)        // 172.16/12
        || (b[0] == 192 && b[1] == 0 && b[2] is 0 or 2)    // 192.0.0.0/24 protocol assignments, 192.0.2/24 documentation
        || (b[0] == 192 && b[1] == 168)                    // 192.168/16
        || (b[0] == 198 && b[1] is 18 or 19)               // 198.18/15 benchmarking
        || (b[0] == 198 && b[1] == 51 && b[2] == 100)      // documentation
        || (b[0] == 203 && b[1] == 0 && b[2] == 113)       // documentation
        || b[0] >= 224);                                   // multicast, reserved, broadcast

    // Only global unicast 2000::/3 is public; of that, the blocks that embed or document an IPv4 or reserved range are not.
    private static bool IsPublicV6(byte[] b)
    {
        if ((b[0] & 0xE0) != 0x20)
            return false;

        return !(
            (b[0] == 0x20 && b[1] == 0x01 && b[2] <= 0x01)            // 2001::/23 protocol assignments, incl. Teredo 2001::/32
            || (b[0] == 0x20 && b[1] == 0x01 && b[2] == 0x0D && b[3] == 0xB8)  // 2001:db8::/32 documentation
            || (b[0] == 0x20 && b[1] == 0x02)                         // 2002::/16 6to4 embeds an IPv4 address
            || (b[0] == 0x3F && b[1] == 0xFF && b[2] <= 0x0F));       // 3fff::/20 documentation
    }
}
