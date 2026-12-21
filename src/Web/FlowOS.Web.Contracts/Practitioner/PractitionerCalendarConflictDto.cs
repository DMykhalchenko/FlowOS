// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Practitioner;

// The practitioner's own view: which of their sessions conflict, and where — Title is the STUDIO's own
// class data (the practitioner already owns it), not personal-calendar content.
// #4952 — TenantId is nullable: a venue-less session has none.
// #4776 — BusyStartUtc/BusyEndUtc are the OVERLAPPING busy block's own bounds (not this session's), so the
// EventDetail banner can name the conflicting time instead of a bare "conflicts". Still no event title:
// PractitionerCalendarBusyBlock carries no content field to leak (privacy-by-construction, see
// GetPractitionerCalendarBusyBlocksQuery's own doc comment) — only the two timestamps it already exposes.
public sealed record PractitionerCalendarConflictDto(
    Guid SessionId, Guid? TenantId, string Title, DateTimeOffset StartUtc, DateTimeOffset EndUtc,
    DateTimeOffset BusyStartUtc, DateTimeOffset BusyEndUtc);

// The studio-admin-facing view (DoD, #4435): only an "unavailable" indicator — no Title, no reason, no
// personal-event content of any kind, because none of those ever crossed into this DTO's shape at all.
public sealed record StudioCalendarConflictDto(Guid SessionId, Guid? TenantId, DateTimeOffset StartUtc, DateTimeOffset EndUtc, bool Unavailable);
