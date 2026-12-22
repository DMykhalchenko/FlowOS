// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Identity;

// The two rows to persist and the two plain values to show once (ADR-0032 §3). The values are never stored and never logged.
public sealed record FirstPartyTokenPair(FirstPartyToken Access, string AccessValue, FirstPartyToken Refresh, string RefreshValue)
{
    public override string ToString() => "***";
}
