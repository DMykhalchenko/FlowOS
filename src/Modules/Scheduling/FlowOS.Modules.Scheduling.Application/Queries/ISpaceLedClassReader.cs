// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// D52-X91 — one class of the space as «Попит» reads it to tell whether a discipline is led here: a dated, not-cancelled, not-draft slot of the tenant,
// whoever owns it. InstructorId is the roster row that leads it; a slot a visiting practitioner owns (rental, invitation) has none, and its leader is the owner.
public sealed record LedClassRow(string? Discipline, DateTimeOffset StartUtc, StudioInstructorId? InstructorId, SlotOwnerKind OwnerKind, Guid OwnerId);

public interface ISpaceLedClassReader
{
    Task<IReadOnlyList<LedClassRow>> GetSinceAsync(TenantId tenantId, DateTimeOffset fromUtc, CancellationToken cancellationToken);
}
