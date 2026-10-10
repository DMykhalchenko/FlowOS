// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Observability;

/// <summary>One reconnect episode as the browser saw it (#7239).</summary>
public sealed record CircuitClientReport(string? Outcome, int DurationMs, bool BannerShown, bool Standalone, bool StartedHidden);
