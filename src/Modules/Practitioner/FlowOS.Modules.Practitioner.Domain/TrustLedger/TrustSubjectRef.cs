// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Practitioner.Domain.TrustLedger;

// DEC-022 / DEC-029 (variant A): a subject in a trust act is referenced by an opaque, PII-free id —
// never a value that code may assume joins to a person row. Opacity is a first-class typed contract:
// `From(PlatformActorId)` is the single type-boundary "swap point", so anonymisation (the sentinel
// swap, blueprint Q6 — procedure deferred to a later compliance milestone) is localised to one place
// and a forward-only move to derived ids for future entries stays open. Guid.Empty is reserved as
// that erasure sentinel, so a live subject can never be empty (trust.subject_must_be_opaque).
public readonly record struct TrustSubjectRef
{
    public Guid Opaque { get; private init; }

    // The single identity boundary: wrap a live PlatformActorId. A live subject is never the
    // reserved erasure sentinel (Guid.Empty), so an empty/default actor is rejected here.
    public static TrustSubjectRef From(PlatformActorId actor)
    {
        if (actor.Value == Guid.Empty)
            throw new InvalidOperationException("trust.subject_must_be_opaque");

        return new TrustSubjectRef { Opaque = actor.Value };
    }

    // Rehydrate an already-opaque stored token (persistence only). NOT an identity boundary and
    // unguarded by design: it must round-trip whatever is on disk, including a future erasure
    // sentinel (blueprint Q6). The value must never be assumed to join to a person row (DEC-022).
    internal static TrustSubjectRef FromStored(Guid opaque) => new() { Opaque = opaque };

    public override string ToString() => Opaque.ToString();
}
