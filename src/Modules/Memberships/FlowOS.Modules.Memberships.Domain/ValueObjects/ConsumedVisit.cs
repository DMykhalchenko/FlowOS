// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Memberships.Domain.ValueObjects;

/// <summary>
/// #3093 — one attendance that has already drawn a visit from this membership.
///
/// <para>This exists because the idempotency it records was previously a <c>HashSet&lt;Guid&gt;</c> held in
/// memory and mapped by nothing. <c>TryConsumeVisit</c> documents "the same attendanceId is never consumed
/// twice", and inside a single loaded instance that was true — but the set was empty again after every
/// reload, so the guarantee did not survive the one thing it exists to defend against: a retry, or a
/// redelivered event, which by definition arrives on a fresh instance.</para>
///
/// <para><b>Durability is only half of it.</b> An in-memory check is also not concurrency-safe: two
/// simultaneous consumptions of the same attendance each read a set that does not yet contain it, and both
/// proceed. That is a double-spend of someone's paid visit, arriving through a race rather than a replay.
/// Persisting the record with a UNIQUE constraint on (membership, attendance) closes both — the database
/// refuses the second one whether it came a millisecond later or a day later.</para>
///
/// <para>Deliberately just the attendance id: this is a set-membership fact, not an audit trail. When the
/// visit was drawn and what it was for already live on <c>VisitConsumed</c>.</para>
/// </summary>
/// <remarks>
/// A sealed CLASS, deviating from the repo's "prefer <c>readonly record struct</c> for value objects"
/// convention, and deliberately: EF owned-entity collections require a reference type, and mapping this to
/// its own table is the entire point — a primitive collection would be stored as JSON in one column, which
/// cannot carry the unique constraint that makes the double-spend impossible. Noted rather than left to be
/// rediscovered, since the struct form compiles right up until <c>OwnsMany</c> fails to bind.
/// </remarks>
public sealed class ConsumedVisit
{
    /// <summary>
    /// #3114 — a surrogate, STORE-GENERATED key, and the reason is not tidiness.
    ///
    /// <para>The key used to be the composite <c>(membership_id, AttendanceId)</c>, every part of it
    /// supplied by us. EF decides whether a child it discovers on a tracked parent is <c>Added</c> or
    /// <c>Modified</c> by asking whether its key already has a value — so a brand-new ConsumedVisit,
    /// arriving with its key fully populated, was classified <c>Modified</c>: an existing row. And since
    /// every property it had was part of that key, the "update" had no non-key column to write, so EF
    /// emitted <b>no SQL at all</b>. Not a failed insert — no statement, no exception, nothing in the
    /// Postgres log.</para>
    ///
    /// <para>That is why the whole #3093/#3099 construction was inert: table, migration, unique index and
    /// mapping all correct and all reachable, writing to a table that never received a row. A key with
    /// <c>ValueGeneratedOnAdd</c> gets a temporary value while the entity is new, which is what makes EF
    /// classify it <c>Added</c>. The guarantee still rests on the unique index over
    /// <see cref="AttendanceId"/>, not on this key.</para>
    /// </summary>
    public Guid Id { get; private set; }

    public Guid AttendanceId { get; private set; }

    /// <summary>DEC-451 — the member of a shared membership who attended; null for the owner and for a personal membership.</summary>
    public Guid? MemberClientId { get; private set; }

    // Required by EF Core.
    private ConsumedVisit() { }

    internal ConsumedVisit(Guid attendanceId, Guid? memberClientId = null)
    {
        AttendanceId = attendanceId;
        MemberClientId = memberClientId;
    }

    internal void MoveTo(Guid? memberClientId) => MemberClientId = memberClientId;
}
