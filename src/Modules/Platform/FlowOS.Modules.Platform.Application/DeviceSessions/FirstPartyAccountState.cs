// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.DeviceSessions;

/// <param name="SecurityStamp">The account's stamp now.</param>
/// <param name="MaySignIn">False for a deleted account or one an operator locked: no token is issued, and none works.</param>
public sealed record FirstPartyAccountState(string SecurityStamp, bool MaySignIn);
