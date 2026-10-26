// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Infrastructure.WebPush;

// A connection to a push endpoint was refused because the host resolved to a non-public address (#8653). Raised inside the HTTP connect
// callback, so HttpClient surfaces it as the InnerException of an HttpRequestException; the sender unwraps it.
public sealed class PushEndpointRefusedException : Exception
{
    // The three standard constructors exist because the BCL exception convention (RCS1194) requires them; only the host one is used.
    public PushEndpointRefusedException()
        : base("push_endpoint.refused")
    {
    }

    public PushEndpointRefusedException(string host)
        : base($"push_endpoint.refused: {host}")
    {
    }

    public PushEndpointRefusedException(string host, Exception innerException)
        : base($"push_endpoint.refused: {host}", innerException)
    {
    }
}
