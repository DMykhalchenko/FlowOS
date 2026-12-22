// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Booking;

// A row of the «Черга» cell (#2517): a waitlist entry with the client NAMED and the class they wait for
// resolved. The Booking module owns neither a client's name (CRM) nor a class title (Scheduling), so the
// three reads are composed here, in the Web layer, rather than joined inside any module (#1904).
// A row that reads "client:… waits for slot:…" names nothing and is useless to an operator.
// #5700 — ClassEndUtc mirrors TenantBookingView: the class's actual end, null when the slot could not be
// resolved rather than derived from ClassStartUtc or the join time. See BookingAdminClient.cs.
public sealed record WaitlistRowView(
    Guid EntryId,
    Guid ClientId,
    Guid SlotId,
    string? ClientName,
    string? ClassTitle,
    DateTimeOffset? ClassStartUtc,
    string Status,
    int Position,
    DateTimeOffset JoinedAtUtc,
    DateTimeOffset? ClassEndUtc = null,
    // #5698 — the client's platform actor, when linked, so the Web layer can resolve their face, same
    // shape as TenantBookingView.ClientActorId.
    Guid? ClientActorId = null,
    // #6294 — the studio whose queue this is, the tenant «Прибрати» acts in. The Teacher facet's queue
    // spans studios, so the row carries it rather than the page assuming the caller's own.
    Guid? TenantId = null);

public interface IWaitlistClient
{
    Task<WaitlistDto> JoinAsync(TenantId tenantId, ClientId clientId, SlotId slotId, int slotCapacity, CancellationToken cancellationToken);
    Task<WaitlistDto?> GetEntryAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken cancellationToken);
    Task LeaveAsync(TenantId tenantId, WaitlistEntryId entryId, CancellationToken cancellationToken);

    // The «Черга» cell's window (#2517): every waitlist entry joined in [from, to], any status, across all
    // clients and all slots — the question the retired lookup screen could not ask.
    Task<IReadOnlyList<WaitlistRowView>> GetInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    // #6294 — the Teacher facet's «Черга»: every entry of the classes the teacher owns or leads, starting
    // in [from, to], any status. A venue-less class has no queue (joining one needs a studio), so only
    // hoteling and led classes can ever contribute rows.
    Task<IReadOnlyList<WaitlistRowView>> GetForTeacherInWindowAsync(PlatformActorId teacherActorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
}
