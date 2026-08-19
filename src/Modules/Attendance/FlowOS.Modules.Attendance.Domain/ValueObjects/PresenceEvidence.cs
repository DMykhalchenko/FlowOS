// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Attendance.Domain.ValueObjects;

/// <summary>
/// #3088 — WHAT KIND OF EVIDENCE stands behind a resolved part, as opposed to what the part resolved TO.
///
/// <para><see cref="Entities.ParticipantPart.Fulfilment"/> already answers "were they there": Present,
/// NotFulfilled, or not yet known. It cannot answer "who says so", and until now neither could anything
/// else: <c>RecordedBy</c> names WHO LAID a part, which is one person by construction, so a part marked by
/// the host and then confirmed by the participant themselves looked identical to one the host marked
/// alone. That pair is the strongest evidence the system can hold — two independent people saying the same
/// thing about the same body — and it was unrepresentable.</para>
///
/// <para><b>Derived, never stored.</b> It is computed from <c>RecordedBy</c> and <c>SelfAttestedAt</c>, so
/// there is no column, no migration, and no ordinal to preserve — unlike <see cref="OccurrenceStatus"/>,
/// where a value inserted in the middle would silently rename every stored row (#3087). Keep it derived:
/// two sources of the same truth drift, and the stored one always wins the argument.</para>
///
/// <para><see cref="Corroborated"/> is the state #3089's anti-gaming gate needs to name. A trust edge whose
/// both ends rest on nothing but self-attestation is exactly what a pair of colluding accounts can
/// manufacture; one end confirmed by someone else is what makes it real.</para>
/// </summary>
public enum PresenceEvidence
{
    /// <summary>Nobody has said anything yet — a Pending part, expected but unresolved.</summary>
    None = 0,

    /// <summary>The host (or another recorder) resolved it. The participant has not spoken.</summary>
    HostMarked = 1,

    /// <summary>The participant resolved it themselves and nobody else has confirmed it.</summary>
    SelfAttested = 2,

    /// <summary>Both: someone recorded it AND the participant confirmed it. The strongest state.</summary>
    Corroborated = 3,
}
