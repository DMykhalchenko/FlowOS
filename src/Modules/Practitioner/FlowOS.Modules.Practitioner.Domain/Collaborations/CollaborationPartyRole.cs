// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.Collaborations;

/// <summary>Which side of a collaboration acted (#5505).</summary>
/// <remarks>
/// Carried on <c>CollaborationEnded</c>, which is serialized into the outbox by ordinal — so this enum is
/// append-only and every value states its own number (AGENTS.md). A practitioner ending a collaboration
/// and a studio ending one are different events with the same name; this is what tells them apart.
///
/// <c>Unknown = 0</c> is RESERVED and never produced by the domain. Outbox rows enqueued before #5505
/// carry no <c>EndedBy</c> at all, and System.Text.Json gives a missing enum member the default 0 — so
/// whichever value sat at 0 would silently claim every pre-#5505 ending as its own. Nothing reads
/// <c>EndedBy</c> yet, which is exactly why this is cheap to get right now: the first consumer that does
/// can tell "written before the field existed" from "the practitioner ended it".
/// </remarks>
public enum CollaborationPartyRole
{
    Unknown = 0,
    Practitioner = 1,
    Studio = 2
}
