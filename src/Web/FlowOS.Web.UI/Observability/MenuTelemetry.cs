// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics;

namespace FlowOS.Web.Observability;

// The trace source of the «Меню» load (#9384). The event that opens the menu arrives on the circuit's open WebSocket, so it has no request span of its own and the Npgsql spans of its reads
// float as unrelated roots; a root «launcher.load» with a child span per awaited step gives them a parent, and the slowest step and the query under it are read off one trace in the Aspire
// dashboard (staging) or Tempo (production). Registered in ObservabilityExtensions.
public static class MenuTelemetry
{
    public const string SourceName = "FlowOS.Web.Menu";

    public static readonly ActivitySource Source = new(SourceName);
}
