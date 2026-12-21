// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Web.Account;

// #12190 — the one place a door reads an account's identity from (see AccountIdentity). Null when no such account exists.
public interface IAccountIdentityReader
{
    Task<AccountIdentity?> ReadAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}
