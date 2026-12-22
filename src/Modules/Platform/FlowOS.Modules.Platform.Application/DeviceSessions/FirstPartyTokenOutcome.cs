// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.DeviceSessions;

// What the shell is told. A refused grant has one answer whatever was wrong with it; the values are shown once and never stored.
public sealed record FirstPartyTokenOutcome(FirstPartyIssuedTokens? Tokens, bool ClientRefused)
{
    public static FirstPartyTokenOutcome Issued(FirstPartyIssuedTokens tokens) => new(tokens, false);
    public static FirstPartyTokenOutcome InvalidClient { get; } = new(null, true);
    public static FirstPartyTokenOutcome InvalidGrant { get; } = new(null, false);
}
