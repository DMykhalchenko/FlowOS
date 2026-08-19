// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Attendance.Domain.ValueObjects;

// DEC-022 / DEC-029 (variant A): opaque, PII-free subject reference — structurally identical
// to Practitioner.Domain.TrustLedger.TrustSubjectRef, defined locally to avoid cross-module
// dependency. Guid.Empty is the reserved erasure sentinel; live subjects are never empty.
public readonly record struct TrustSubjectRef
{
    public Guid Opaque { get; private init; }

    public static TrustSubjectRef From(PlatformActorId actor)
    {
        if (actor.Value == Guid.Empty)
            throw new InvalidOperationException("trust.subject_must_be_opaque");
        return new TrustSubjectRef { Opaque = actor.Value };
    }

    internal static TrustSubjectRef FromStored(Guid opaque) => new() { Opaque = opaque };

    public override string ToString() => Opaque.ToString();
}
