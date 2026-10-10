// SPDX-License-Identifier: Apache-2.0
using Microsoft.JSInterop;

namespace FlowOS.Web.Observability;

// #7243 — the one server round trip circuit-telemetry.js times after a person comes back. A half-dead
// socket raises no close event, so the framework opens no reconnect episode and nothing is counted; an
// interop call rides the same circuit connection, so how long it takes to answer is the hang itself.
public static class CircuitProbe
{
    public const string MethodName = "FlowOS.CircuitProbe";

    [JSInvokable(MethodName)]
    public static ValueTask<bool> Ping() => ValueTask.FromResult(true);
}
