// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Web.Booking;

namespace FlowOS.Tests.Component;

// DEC-133 (#5894) — the account a booking-path test books as: an email-keyed one by default, which is what
// every test written before the lookup existed assumed (they passed an email claim through).
internal sealed class FixedLinkedClientCommandLookup(string? email = "actor@example.com", string? phone = null)
    : ILinkedClientCommandLookup
{
    public Task<ResolveOrCreateLinkedClientCommand> ForAsync(
        TenantId tenantId, PlatformActorId actorId, ClientOrigin origin, CancellationToken cancellationToken)
        => Task.FromResult(new ResolveOrCreateLinkedClientCommand(tenantId, actorId, email, Phone: phone, Origin: origin));
}
