// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Modules.Relationships.Domain.Aggregates;

// «Попросити контакти» (DEC-422, D52-V3, #11042): a space or a teacher asks a person who keeps their contact closed to open it. The person answers in «Потребує дії» — «Відкрити» or «Не зараз». After «Не зараз» the SAME
// asker cannot ask the SAME person again for WaitAfterDecline.
//
// Platform-scoped, and the person owns it: ActorId is the person asked, the data subject, so the request goes with them on an erasure. The asker is a plain Guid inside ContactAskerRef and never a TenantId
// (PlatformOwned_Implementations_MustNotCarry_ATenantId). Because no tenant filter protects a read by the asker, the Web client proves the right to ask (ISpaceAuthority, the linked client, an open edge) before it sends and
// before it reads; nothing in this aggregate can.
//
// The rules that span several requests — one open request per pair, and the waiting time after a decline — cannot be held by one instance. The handler reads the latest declined request of the pair and calls EnsureMayAsk; the
// first is also held, race-proof, by a partial unique index (the same split as CollaborationRecommendation).
public sealed class ContactRequest : IPlatformOwned, IHasDomainEvents
{
    // Free text sent to a person who owes the asker nothing, copied into the outbox payload — bounded, as CollaborationRecommendation.MaxNoteLength is.
    public const int MaxReasonLength = 500;

    // DEC-422 item 5: counted from the answer time of the latest declined request of the same asker and person.
    public static readonly TimeSpan WaitAfterDecline = TimeSpan.FromDays(30);

    // DEC-422 item 10 (owner, D52-X7a): an ask nobody answers lapses. Its row leaves the person's «Потребує дії», the asker's card reads «запит без відповіді», and the asker may ask again at once (no waiting time, unlike a decline). There is no withdrawal: an eternal row would be pressure on the person.
    public static readonly TimeSpan ExpiresAfter = TimeSpan.FromDays(30);

    private readonly List<object> _domainEvents = [];

    public ContactRequestId Id { get; private set; }
    public PlatformActorId ActorId => StudentId;
    public PlatformActorId StudentId { get; private set; }

    // Stored as two scalars, like FollowEdge's pair: a discriminator that lives only in C# is one the database cannot index, and this pair is what the open-request index and the waiting time are keyed on.
    public ContactAskerKind AskerKind { get; private set; }
    public Guid AskerId { get; private set; }

    public ContactAskerRef Asker => new(AskerKind, AskerId);

    // Who pressed the button on the asker's side — for the person's sheet and for audit, never the pair the waiting time counts over: a second administrator of one space must not step round it.
    public PlatformActorId RequestedBy { get; private set; }

    public string? Reason { get; private set; }
    public ContactRequestStatus Status { get; private set; }
    public DateTimeOffset RequestedAtUtc { get; private set; }
    public DateTimeOffset? AnsweredAtUtc { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    private ContactRequest() { }

    private ContactRequest(
        ContactRequestId id,
        PlatformActorId student,
        ContactAskerRef asker,
        PlatformActorId requestedBy,
        string? reason,
        DateTimeOffset now)
    {
        Id = id;
        StudentId = student;
        AskerKind = asker.Kind;
        AskerId = asker.Id;
        RequestedBy = requestedBy;
        Reason = reason;
        Status = ContactRequestStatus.Open;
        RequestedAtUtc = now;
    }

    public static ContactRequest Ask(
        ContactAskerRef asker,
        PlatformActorId requestedBy,
        PlatformActorId student,
        string? reason,
        DateTimeOffset now)
    {
        if (requestedBy == student || (asker.Kind == ContactAskerKind.Teacher && asker.Id == student.Value))
            throw new InvalidOperationException("relationships.contact_ask_self_forbidden");

        var trimmed = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (trimmed?.Length > MaxReasonLength)
            throw new InvalidOperationException("relationships.contact_ask_reason_too_long");

        var request = new ContactRequest(ContactRequestId.New(), student, asker, requestedBy, trimmed, now);
        request._domainEvents.Add(new ContactAsked(request.Id, student, asker, requestedBy, trimmed, now));
        return request;
    }

    // The waiting time after a decline, as a rule over the pair: the handler passes the answer time of the latest declined request of this asker and person (null when there is none).
    public static void EnsureMayAsk(DateTimeOffset? lastDeclinedAtUtc, DateTimeOffset now)
    {
        if (lastDeclinedAtUtc is { } declined && now < declined + WaitAfterDecline)
            throw new InvalidOperationException("relationships.contact_ask_cooldown");
    }

    // «Відкрити»: the person chose the channels to open. At least one — opening nothing is «Не зараз».
    public void Open(bool phone, bool email, DateTimeOffset now)
    {
        EnsureOpen();
        if (!phone && !email)
            throw new InvalidOperationException("relationships.contact_ask_channel_required");

        Status = ContactRequestStatus.Opened;
        AnsweredAtUtc = now;
        _domainEvents.Add(new ContactAskOpened(Id, StudentId, Asker, OpensPhone: phone, OpensEmail: email, now));
    }

    // The sweep asks this; the aggregate does not expire itself.
    public bool IsDue(DateTimeOffset now) => Status == ContactRequestStatus.Open && now >= RequestedAtUtc + ExpiresAfter;

    // Nobody answered in ExpiresAfter. A distinct state, not a decline: no answer time is recorded and no waiting time follows, so the pair is free to ask again.
    public void Expire(DateTimeOffset now)
    {
        EnsureOpen();
        Status = ContactRequestStatus.Expired;
        _domainEvents.Add(new ContactAskExpired(Id, StudentId, Asker, now));
    }

    // «Не зараз».
    public void Decline(DateTimeOffset now)
    {
        EnsureOpen();
        Status = ContactRequestStatus.Declined;
        AnsweredAtUtc = now;
        _domainEvents.Add(new ContactAskDeclined(Id, StudentId, Asker, now));
    }

    // The account of the person who pressed the button was erased. The row stays — the person asked still has it in their history and an open one holds its place in the index — but it must stop pointing at a person
    // and carrying their words. A FRESH id, not Guid.Empty: several anonymised rows for one pair must not collide on a shared placeholder (as CollaborationRecommendation.AnonymiseRecommender).
    public void AnonymiseRequester()
    {
        // A teacher asks as themself: the asker IS the person who pressed, so the erased teacher's id would stay on the row as AskerId and still point at them. It gets a fresh id too (a space's id is not a person's, and stays).
        if (AskerKind == ContactAskerKind.Teacher && AskerId == RequestedBy.Value)
            AskerId = Guid.NewGuid();

        RequestedBy = new PlatformActorId(Guid.NewGuid());
        Reason = null;
    }

    private void EnsureOpen()
    {
        if (Status != ContactRequestStatus.Open)
            throw new InvalidOperationException("relationships.contact_ask_not_open");
    }
}
