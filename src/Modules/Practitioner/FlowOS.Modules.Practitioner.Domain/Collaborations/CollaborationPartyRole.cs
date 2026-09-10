// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.Collaborations;

/// <summary>Which side of a collaboration acted (#5505).</summary>
/// <remarks>
/// Carried on <c>CollaborationEnded</c>, which is serialized into the outbox by ordinal — so this enum is
/// append-only and every value states its own number (AGENTS.md). A practitioner ending a collaboration
/// and a studio ending one are different events with the same name; this is what tells them apart.
/// </remarks>
public enum CollaborationPartyRole
{
    Practitioner = 0,
    Studio = 1
}
