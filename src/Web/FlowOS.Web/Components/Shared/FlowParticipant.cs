// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

/// <summary>
/// A participant row in the §4a Учасники section (учні/клієнти added during creation).
/// <paramref name="Element"/> is the discipline element (wood/fire/earth/metal/water) that tints the
/// avatar; empty falls back to a neutral tint.
/// <paramref name="Settlement"/> is how this participant is settled for a PRICED class (#3416); it is
/// rendered only when the caller sets <c>ShowSettlement</c>, since the component cannot know the price.
/// </summary>
public sealed record FlowParticipant(
    string Id,
    string Name,
    string Detail,
    string Element = "",
    ParticipantSettlement Settlement = ParticipantSettlement.Unsettled);

/// <summary>
/// How a host-added participant is settled, chosen at add time (#3416, DEC-071 as refined 2026-07-31 +
/// DEC-072). Persisted as a settlement row against the participant's ORDER on save — never as a field on
/// <c>Booking</c>, which holds no money state.
/// </summary>
public enum ParticipantSettlement
{
    /// <summary>
    /// The default under EVERY tenant payment policy, and the only value that asserts nothing: no
    /// settlement row is written, the order keeps its balance, and the student is offered the pay key
    /// wherever online payment is available. The two values below each assert a fact, so each is chosen by
    /// a person — a default that writes a receipt nobody confirmed is the presumption DEC-071 rejected.
    /// </summary>
    Unsettled = 0,

    /// <summary>Money was received away from a provider — cash or terminal at the desk (<c>RecordOfflinePayment</c>).</summary>
    PaidAtDesk = 1,

    /// <summary>The studio waives the charge — a guest, a make-good, one of their own (<c>RecordComp</c>).</summary>
    Comped = 2,
}
