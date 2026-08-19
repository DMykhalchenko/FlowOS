// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Memberships.Domain.Aggregates;

/// <summary>
/// #3733 — persisted by ORDINAL, exactly like <see cref="MembershipStatus"/>, so this enum is APPEND-ONLY
/// and every value carries its number explicitly.
///
/// <para>Inserting a value renumbers every value after it and SILENTLY RELABELS rows already in the
/// database — no exception, no failing test, no migration to point at. A new value goes at the END,
/// whatever reading order suggests. Renaming is free; reordering is not. This is not hypothetical: the
/// natural place for a new intermediate state here would be between <see cref="Requested"/> and
/// <see cref="Completed"/>, which would turn every stored Completed purchase into a Cancelled one.</para>
/// </summary>
public enum MembershipPurchaseStatus
{
    Requested = 1,
    Completed = 2,
    Cancelled = 3,
}
