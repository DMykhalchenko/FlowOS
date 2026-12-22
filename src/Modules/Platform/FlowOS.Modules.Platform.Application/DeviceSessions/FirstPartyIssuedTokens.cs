// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;

namespace FlowOS.Modules.Platform.Application.DeviceSessions;

// The plain values of one grant, shown once and never stored or logged.
public sealed record FirstPartyIssuedTokens(string AccessToken, string RefreshToken, int ExpiresInSeconds)
{
    public static FirstPartyIssuedTokens From(FirstPartyTokenPair pair)
        => new(pair.AccessValue, pair.RefreshValue, (int)DeviceSession.AccessLifetime.TotalSeconds);

    public override string ToString() => "***";
}
