// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Domain.Subscriptions;

// The discriminated subject a Pro subscription belongs to — a studio (TenantId) OR a solo practitioner
// (PlatformActorId), never both. It carries the subject's Guid + a Kind, NOT a foreign key into either
// identity: a practitioner is a platform user with no tenant (anti-capture, Article II), and the
// PlatformDbContext this aggregate lives in must never be joined to a TenantDbContext. Storing an opaque
// (Kind, Guid) keeps one aggregate serving both subjects without a cross-context FK.
public readonly record struct SubscriptionSubject(SubscriptionSubjectKind Kind, Guid Id)
{
    public static SubscriptionSubject Studio(TenantId tenantId) => new(SubscriptionSubjectKind.Studio, tenantId.Value);

    public static SubscriptionSubject Practitioner(PlatformActorId actorId) => new(SubscriptionSubjectKind.Practitioner, actorId.Value);
}
