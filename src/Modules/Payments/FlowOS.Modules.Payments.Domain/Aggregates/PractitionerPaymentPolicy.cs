// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Aggregates;

// #11745 (owner, 2026-11-30) — a teacher's own payment rules for the classes she holds in a rented hall: the payment timing and «приймаємо готівку». The rules of such a class are taken first from the teacher and, where she has
// not set them, from the studio of the hall (TenantPaymentPolicy). So each value is NULLABLE: null is «not set», and falls back to the studio's; it is not a third state of the rule.
//
// Platform-owned (IPlatformOwned): it belongs to a person, never to a studio, and carries no TenantId. A singleton per person — ActorId is the identity, as TenantId is for the studio's policy. Absent row ⇒ nothing set.
public sealed class PractitionerPaymentPolicy : IPlatformOwned
{
    public PlatformActorId ActorId { get; private set; }

    // Null = not set: the studio's PaymentTimingPolicy governs.
    public PaymentTimingPolicy? TimingPolicy { get; private set; }

    // Null = not set: the studio's «приймаємо готівку» governs.
    public bool? CashAccepted { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    // Required by EF Core for materialization.
    private PractitionerPaymentPolicy() { }

    private PractitionerPaymentPolicy(PlatformActorId actorId, DateTimeOffset now)
    {
        ActorId = actorId;
        UpdatedAt = now;
    }

    public static PractitionerPaymentPolicy Create(PlatformActorId actorId, DateTimeOffset now) => new(actorId, now);

    // Both values are set together (the teacher's settings page saves its two controls at once); null clears one back to «not set».
    public void Set(PaymentTimingPolicy? timingPolicy, bool? cashAccepted, DateTimeOffset now)
    {
        if (timingPolicy is { } timing && !Enum.IsDefined(timing))
            throw new InvalidOperationException("payment.timing_policy_invalid");

        TimingPolicy = timingPolicy;
        CashAccepted = cashAccepted;
        UpdatedAt = now;
    }
}
