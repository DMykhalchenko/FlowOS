// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Sockets;
using FlowOS.Modules.Notifications.Domain.ValueObjects;

namespace FlowOS.Modules.Notifications.Infrastructure.WebPush;

// THE CONNECTION-TIME HALF OF THE PUSH ENDPOINT CHECK (#8653, AUD-NOTI-003).
//
// Registration checks the URL, but a public host NAME can resolve to a private address later (DNS rebinding). So the address is checked where
// it is used: this is the SocketsHttpHandler.ConnectCallback, it resolves the host ITSELF, refuses unless every answer is public, and connects
// to the address it validated — there is no second lookup between the check and the connect. Same range definition as registration
// (PushEndpointPolicy.IsPublicAddress).
public sealed class PushConnectionGuard
{
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> _resolve;
    private readonly Func<IPAddress, int, CancellationToken, ValueTask<Stream>> _connect;

    public PushConnectionGuard()
        : this(static (host, ct) => Dns.GetHostAddressesAsync(host, ct), ConnectSocketAsync)
    {
    }

    public PushConnectionGuard(
        Func<string, CancellationToken, Task<IPAddress[]>> resolve,
        Func<IPAddress, int, CancellationToken, ValueTask<Stream>> connect)
    {
        _resolve = resolve;
        _connect = connect;
    }

    public ValueTask<Stream> ConnectAsync(SocketsHttpConnectionContext context, CancellationToken cancellationToken)
        => ConnectAsync(context.DnsEndPoint.Host, context.DnsEndPoint.Port, cancellationToken);

    public async ValueTask<Stream> ConnectAsync(string host, int port, CancellationToken cancellationToken)
    {
        var addresses = IPAddress.TryParse(host, out var literal)
            ? [literal]
            : await _resolve(host, cancellationToken).ConfigureAwait(false);

        // One non-public answer refuses the host: a name that is only SOMETIMES private is exactly what rebinding is.
        if (addresses.Length == 0 || addresses.Any(a => !PushEndpointPolicy.IsPublicAddress(a)))
            throw new PushEndpointRefusedException(host);

        SocketException? last = null;
        foreach (var address in addresses)
        {
            try
            {
                return await _connect(address, port, cancellationToken).ConfigureAwait(false);
            }
            catch (SocketException ex)
            {
                last = ex;
            }
        }

        throw last!;
    }

    private static async ValueTask<Stream> ConnectSocketAsync(IPAddress address, int port, CancellationToken cancellationToken)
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
