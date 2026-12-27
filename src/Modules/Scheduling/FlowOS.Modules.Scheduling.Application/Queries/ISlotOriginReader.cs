// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Modules.Scheduling.Application.Queries;

// Who a class belongs to, where it is, and in what format — for each of a SET of slot ids, across tenants, and nothing else.
// «Мої учні» tells a teacher where a student comes to them (особисто · оренда · онлайн · студія, D27-T2), and the teacher-client
// chain row carries no place (INV-REL-003/005), so Web reads it here by the occurrence's class. A slot that does not exist is absent.
//
// CROSS-TENANT BY DESIGN, safe on the same precondition as IScheduleSlotTitleLookup: the ids come from rows the caller was already
// allowed to read, never from a request.
public interface ISlotOriginReader
{
    Task<IReadOnlyDictionary<Guid, SlotOrigin>> GetOriginsAsync(IReadOnlyCollection<Guid> slotIds, CancellationToken cancellationToken);
}

// TenantId is the venue (a studio's own class, or the hall a practitioner rents); null for a class with no venue. OwnerKind answers
// whose class it is (DEC-094).
public sealed record SlotOrigin(SlotOwnerKind OwnerKind, Guid? TenantId, ClassFormat Format, DateTimeOffset? StartUtc = null);
