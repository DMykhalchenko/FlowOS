// SPDX-License-Identifier: Apache-2.0
using System.Text;
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using BookingAggregate = FlowOS.Modules.Booking.Domain.Entities.Booking;

namespace FlowOS.Modules.Booking.Application.Queries;

public sealed record BookingDto(
    Guid Id,
    // #7480 / DEC-276 — the booking's discriminated subject, mirroring Booking.SubjectKind/SubjectId.
    // Until now this DTO carried a bare Guid ClientId and From() read b.ClientId.Value, which THROWS for a
    // PlatformActor subject (design note §7.1): once a practitioner's leased-hall booking (actor subject +
    // tenant of place) can flow through the ~15 readers that build this DTO, every one of them would fail
    // here — at From() — before its own line. Carrying the subject makes From() total; the backward-
    // compatible ClientId property below keeps the ~89 existing Client-subject readers unchanged.
    BookingSubjectKind SubjectKind,
    Guid SubjectId,
    Guid SlotId,
    string Status,
    DateTimeOffset RequestedAtUtc,
    DateTimeOffset? ConfirmedAtUtc,
    DateTimeOffset? CancelledAtUtc,
    string? CancellationReasonCode,
    // #3120 — the membership this booking was made against, recorded at booking time (#3108). Projected
    // so consumption at seal can draw on the membership that ADMITTED the person, rather than resolving
    // one again at spend time: a client may hold several at once, so a re-resolve can legitimately pick a
    // different one than the booking did and spend the wrong person's visit. Null means pay-per-class.
    //
    // Confined to the Booking Application layer and to Web-layer clients rendered server-side — no
    // *Endpoints.cs returns BookingDto, so adding it opens no JSON field to any client.
    Guid? MembershipId = null,
    // #7256 — where the booking came from, for the sign-up list's own audience. The same confinement as
    // above applies: it must not become a field of any JSON response.
    AttributionInfo? Attribution = null,
    // #8065 — when the person went into the online room through FlowOS (Booking.OnlineJoinedAtUtc), so an occurrence
    // opened AFTER the join can still record the self-attestation the consumed OnlineJoined event had nowhere to land.
    // The same confinement as above applies.
    DateTimeOffset? OnlineJoinedAtUtc = null,
    // DEC-274 item 2 (#7474) — true only on the DTO a cancellation returns when it came after the window.
    bool CancelledWithoutRefund = false,
    // #7370 / DEC-233 — how the person attends; InPerson for a booking that never chose.
    AttendanceMode AttendanceMode = AttendanceMode.InPerson)
{
    public BookingSubject Subject => new(SubjectKind, SubjectId);

    // Backward-compatible view for every existing tenant-scoped consumer, mirroring Booking.ClientId:
    // throws only for a PlatformActor subject, a value a reader can meet only once the route by owner opens
    // (#7480 slice e). Each reader that could then receive one is audited in slice (d); until then this
    // keeps the ~89 current Client-subject reads compiling and meaning exactly what they did.
    public Guid ClientId => SubjectKind == BookingSubjectKind.Client
        ? SubjectId
        : throw new InvalidOperationException("booking.client_id_not_applicable_for_platform_subject");

    // A record's synthesized ToString reads EVERY public property, ClientId included, so for an actor subject a
    // log line or a failed assertion would throw from inside the formatter. Printing the positional members
    // by hand keeps ToString total; the backward-compatible ClientId stays out of it.
    private bool PrintMembers(StringBuilder builder)
    {
        builder.Append(nameof(Id)).Append(" = ").Append(Id)
            .Append(", ").Append(nameof(SubjectKind)).Append(" = ").Append(SubjectKind)
            .Append(", ").Append(nameof(SubjectId)).Append(" = ").Append(SubjectId)
            .Append(", ").Append(nameof(SlotId)).Append(" = ").Append(SlotId)
            .Append(", ").Append(nameof(Status)).Append(" = ").Append(Status);
        return true;
    }

    public static BookingDto From(BookingAggregate b) => new(
        b.Id.Value,
        b.SubjectKind,
        b.SubjectId,
        b.SlotId.Value,
        b.Status.ToString(),
        b.RequestedAtUtc,
        b.ConfirmedAtUtc,
        b.CancelledAtUtc,
        b.CancellationReasonCode,
        b.MembershipId,
        b.Attribution,
        b.OnlineJoinedAtUtc,
        b.CancelledWithoutRefund,
        b.AttendanceMode);
}
