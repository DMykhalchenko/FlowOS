// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.BuildingBlocks.Infrastructure.Net;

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
        : this(static (host, ct) => Dns.GetHostAddressesAsync(host, ct), PublicAddressConnection.ConnectSocketAsync)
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

    public ValueTask<Stream> ConnectAsync(string host, int port, CancellationToken cancellationToken)
        => PublicAddressConnection.ConnectAsync(
            host, port, _resolve, _connect, static h => new PushEndpointRefusedException(h), cancellationToken);
}
