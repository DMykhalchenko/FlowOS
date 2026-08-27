// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.BuildingBlocks.Domain.Privacy;

// WHO a piece of personal data is about, as an opaque (Kind, Id) pair rather than a foreign key.
// Structurally the same shape as Payments' ConnectionOwner, Platform's SubscriptionSubject and
// Scheduling's SlotOwner — deliberately, for the same reason they are the same as each other: a
// subject may be a tenant-local client or a platform actor with no tenant, and a type that could
// only express one of the two would make the other inexpressible rather than merely unbuilt.
//
// The projection resolves Client subjects onto the actor that owns them (#4618); that resolution is
// CRM's knowledge and happens once, inside the tenant scope the event arrived with. It is not this
// type's job, and deliberately so — an event knows which client it concerns, and knows nothing about
// accounts.
public readonly record struct PersonalDataSubject(PersonalDataSubjectKind Kind, Guid Id, TenantId? TenantId)
{
    public static PersonalDataSubject Client(TenantId tenantId, Guid clientId) =>
        new(PersonalDataSubjectKind.Client, clientId, tenantId);

    public static PersonalDataSubject Actor(PlatformActorId actorId) =>
        new(PersonalDataSubjectKind.Actor, actorId.Value, null);

    // What default(PersonalDataSubject) reads as — data about nobody. A projector must drop such a
    // record rather than file it somewhere, because "somewhere" would be another person's export.
    public bool IsUnknown => Id == Guid.Empty;
}
