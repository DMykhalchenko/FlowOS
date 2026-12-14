// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Sockets;
using FlowOS.BuildingBlocks.Domain.Net;

namespace FlowOS.BuildingBlocks.Infrastructure.Net;

// The connection-time half of PublicEndpointPolicy: a public host NAME can resolve to a private address later (DNS
// rebinding), so the host is resolved here, refused unless every answer is public, and the validated address is connected.
public static class PublicAddressConnection
{
    public static async ValueTask<Stream> ConnectAsync(
        string host,
        int port,
        Func<string, CancellationToken, Task<IPAddress[]>> resolve,
        Func<IPAddress, int, CancellationToken, ValueTask<Stream>> connect,
        Func<string, Exception> refused,
        CancellationToken cancellationToken)
    {
        var addresses = IPAddress.TryParse(host, out var literal)
            ? [literal]
            : await resolve(host, cancellationToken).ConfigureAwait(false);

        // One non-public answer refuses the host: a name that is only SOMETIMES private is exactly what rebinding is.
        if (addresses.Length == 0 || addresses.Any(a => !PublicEndpointPolicy.IsPublicAddress(a)))
            throw refused(host);

        SocketException? last = null;
        foreach (var address in addresses)
        {
            try
            {
                return await connect(address, port, cancellationToken).ConfigureAwait(false);
            }
            catch (SocketException ex)
            {
                last = ex;
            }
        }

        throw last!;
    }

    public static async ValueTask<Stream> ConnectSocketAsync(IPAddress address, int port, CancellationToken cancellationToken)
    {
        var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(new IPEndPoint(address, port), cancellationToken).ConfigureAwait(false);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}
