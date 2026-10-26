// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Domain.Conversion;

// A public, unauthenticated lead captured by the locale-density conversion form (#2635): a practitioner
// in a city where FlowOS has no density yet, keyed on city, so coverage-map expansion can reach out when
// density is near (docs/ui/components/ConversionForm/spec.md; growth-and-external-integrations.md
// §Coverage map). NOT a studio sales lead or a «request access» form — that motion was retired by #1410.
//
// Platform-scoped but ACTOR-LESS: deliberately NOT IPlatformOwned. There is no PlatformActorId because the
// visitor has no account — that is the whole point (their locale has no studio, and they are not converting
// toward one). It carries no TenantId for the same reason: the locale has no tenant yet. That is exactly what
// IPlatformGlobal names (#3540/#3554), and declaring it is what makes the renunciation visible to a guard:
// until #5104 this aggregate said all of the above in a comment and nothing checked a word of it, which is
// structurally indistinguishable from an aggregate that simply forgot tenancy (AGENTS.md → Development Rules).
public sealed class ConversionLead : IHasDomainEvents, IPlatformGlobal
{
    // Column caps, enforced here AND used by the EF mapping so the two never drift. A public,
    // unauthenticated POST is exactly where an over-length value arrives, and without a domain guard it
    // would only surface as a DbUpdateException (22001) at SaveChanges — a 500, not a field error.
    public const int MaxNameLength = 200;
    public const int MaxSpaceNameLength = MaxNameLength;
    public const int MaxEmailLength = 256;
    public const int MaxCityLength = 200;
    public const int MaxDisciplineLength = 100;

    private readonly List<object> _domainEvents = [];

    public ConversionLeadId Id { get; private set; }
    // The name of the SPACE the applicant wants here (board BringFlowOS, «Назва простору»; DEC-312, owner 2026-10-26).
    // It was the visitor's own name before the board: a row captured earlier holds a person's name here, and no
    // role, no contact — those rows keep their e-mail instead.
    public string SpaceName { get; private set; } = string.Empty;

    // Null for a lead captured from the board's form: it asks for a phone or a Telegram handle in place of the e-mail.
    public Email? Email { get; private set; }

    public ConversionLeadRole? Role { get; private set; }

    // A new personal datum (DEC-312): kept only for an open lead and anonymised on close (DEC-323, #7588), never
    // passed to a space or a student, and not copied into the administrators' alert.
    public LeadContact? Contact { get; private set; }
    public string City { get; private set; } = string.Empty;
    public string? Discipline { get; private set; }
    public AttributionInfo? Attribution { get; private set; }
    public DateTimeOffset SubmittedAtUtc { get; private set; }

    // #4076 — the terminal state #3922's ruling said this aggregate needed before a re-alert sweep could
    // ever exist: without it, nothing can tell a lead answered from one still waiting, so a periodic sweep
    // would page administrators about the same lead forever.
    //
    // #6022 — ResolvedBy holds the operator's PlatformActorId, never a display name (it used to mirror
    // PrivacyRequest's free-text ResolvedBy; DEC-137 §7 forbids a raw phone/email/Telegram id here, and
    // Identity.Name IS a phone number for a phone-keyed account).
    //
    // #7588 — ResolvedBy / ResolvedAtUtc are the operator and the moment of the LAST step taken on the lead, not only of
    // its closing: the row still answers «who moved it last, and when» while it is open.
    public ConversionLeadStatus Status { get; private set; }
    public PlatformActorId? ResolvedBy { get; private set; }
    public DateTimeOffset? ResolvedAtUtc { get; private set; }

    // The board's step «Перенесли розклад» (imported from the applicant's table): a mark, not a state — DEC-323 names five
    // states and this step sits between two of them.
    public DateTimeOffset? ScheduleMovedAtUtc { get; private set; }

    public bool IsOpen => Status is ConversionLeadStatus.Unanswered or ConversionLeadStatus.Answered or ConversionLeadStatus.BookingShown;

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    private ConversionLead() { }

    private ConversionLead(
        ConversionLeadId id,
        string spaceName,
        Email? email,
        ConversionLeadRole? role,
        LeadContact? contact,
        string city,
        string? discipline,
        AttributionInfo? attribution,
        DateTimeOffset now)
    {
        Id = id;
        SpaceName = spaceName;
        Email = email;
        Role = role;
        Contact = contact;
        City = city;
        Discipline = discipline;
        Attribution = attribution;
        SubmittedAtUtc = now;
        Status = ConversionLeadStatus.Unanswered;
    }

    // Dedupe by (Email, City) is a cross-row rule the aggregate cannot see on its own — enforced by the
    // application handler checking the repository before this factory, plus a DB unique index as the hard
    // backstop (mirrors PrivacyRequest's INV-PRIV-001 shape). Attribution is first-touch context read
    // server-side from AttributionCookie, never a form field.
    public static ConversionLead Capture(
        string? name,
        string? email,
        string? city,
        string? discipline,
        AttributionInfo? attribution,
        DateTimeOffset now)
    {
        var trimmedName = name?.Trim() ?? string.Empty;
        if (trimmedName.Length == 0)
            throw new InvalidOperationException("conversion.name_required");
        if (trimmedName.Length > MaxNameLength)
            throw new InvalidOperationException("conversion.name_too_long");

        if (!BuildingBlocks.Domain.Contact.Email.TryCreate(email, out var parsedEmail))
            throw new InvalidOperationException("conversion.email_invalid");
        if (parsedEmail.Value.Length > MaxEmailLength)
            throw new InvalidOperationException("conversion.email_too_long");

        var trimmedCity = city?.Trim() ?? string.Empty;
        if (trimmedCity.Length == 0)
            throw new InvalidOperationException("conversion.city_required");
        if (trimmedCity.Length > MaxCityLength)
            throw new InvalidOperationException("conversion.city_too_long");

        var normalizedDiscipline = string.IsNullOrWhiteSpace(discipline) ? null : discipline.Trim();
        if (normalizedDiscipline is { Length: > MaxDisciplineLength })
            throw new InvalidOperationException("conversion.discipline_too_long");

        var lead = new ConversionLead(
            ConversionLeadId.New(), trimmedName, parsedEmail, null, null, trimmedCity, normalizedDiscipline, attribution, now);

        lead._domainEvents.Add(new ConversionLeadCaptured(
            lead.Id, trimmedName, parsedEmail, trimmedCity, normalizedDiscipline, now));
        return lead;
    }

    /// <summary>
    /// An application from the board's form (DEC-312): who is asking, the space's name, a phone or a Telegram handle,
    /// the city. The e-mail and the discipline are not asked any more. Dedupe by <c>(Contact, City)</c> is the
    /// application handler's lookup plus a unique index, as for <see cref="Capture"/>.
    /// </summary>
    public static ConversionLead CaptureRequest(
        ConversionLeadRole role,
        string? spaceName,
        string? contact,
        string? city,
        AttributionInfo? attribution,
        DateTimeOffset now)
    {
        if (!Enum.IsDefined(role))
            throw new InvalidOperationException("conversion.role_invalid");

        var trimmedName = spaceName?.Trim() ?? string.Empty;
        if (trimmedName.Length == 0)
            throw new InvalidOperationException("conversion.name_required");
        if (trimmedName.Length > MaxSpaceNameLength)
            throw new InvalidOperationException("conversion.name_too_long");

        if (!LeadContact.TryParse(contact, out var parsedContact))
            throw new InvalidOperationException("conversion.contact_invalid");

        var trimmedCity = city?.Trim() ?? string.Empty;
        if (trimmedCity.Length == 0)
            throw new InvalidOperationException("conversion.city_required");
        if (trimmedCity.Length > MaxCityLength)
            throw new InvalidOperationException("conversion.city_too_long");

        var lead = new ConversionLead(
            ConversionLeadId.New(), trimmedName, null, role, parsedContact, trimmedCity, null, attribution, now);

        lead._domainEvents.Add(new ConversionLeadCaptured(lead.Id, trimmedName, null, trimmedCity, null, now, role));
        return lead;
    }

    /// <summary>
    /// An operator got in touch with this lead — recorded so the lead stops reading as waiting («звʼязалися»).
    /// </summary>
    public void Answer(PlatformActorId resolvedBy, DateTimeOffset now) => Advance(ConversionLeadStatus.Unanswered, ConversionLeadStatus.Answered, resolvedBy, now);

    /// <summary>The applicant's schedule was moved over from their table — the step between «звʼязалися» and «показали запис».</summary>
    public void MarkScheduleMoved(PlatformActorId by, DateTimeOffset now)
    {
        EnsureOpen();
        if (Status is not ConversionLeadStatus.Answered)
            throw new InvalidOperationException("conversion.lead_step_out_of_order");
        if (ScheduleMovedAtUtc is not null)
            throw new InvalidOperationException("conversion.schedule_already_moved");

        ScheduleMovedAtUtc = now;
        ResolvedBy = by;
        ResolvedAtUtc = now;
    }

    /// <summary>The booking and the payment were shown to the applicant («показали запис»).</summary>
    public void ShowBooking(PlatformActorId by, DateTimeOffset now) => Advance(ConversionLeadStatus.Answered, ConversionLeadStatus.BookingShown, by, now);

    /// <summary>The applicant passed the wizard and the space exists («простір створено») — the lead closes.</summary>
    public void CloseWithSpace(PlatformActorId by, DateTimeOffset now) => Advance(ConversionLeadStatus.BookingShown, ConversionLeadStatus.SpaceCreated, by, now);

    /// <summary>
    /// An operator decided this lead needs no reply or is not for now («не зараз») — recorded, not deleted, so the row
    /// stays the audit trail of what happened to it. Allowed from any open state.
    /// </summary>
    public void Dismiss(PlatformActorId resolvedBy, DateTimeOffset now)
    {
        EnsureOpen();
        Close(ConversionLeadStatus.Dismissed, resolvedBy, now);
    }

    /// <summary>
    /// The contact in full, for the audited key on the lead list (DEC-323). Only an open lead keeps one: a closed lead was
    /// anonymised, and a lead from the earlier form never had it.
    /// </summary>
    public LeadContact RevealContact() => Contact ?? throw new InvalidOperationException("conversion.contact_not_kept");

    // One step forward, from exactly the state before it: a step cannot be skipped, because the row is the record of what
    // was done for this applicant, in the order it was done.
    private void Advance(ConversionLeadStatus from, ConversionLeadStatus to, PlatformActorId by, DateTimeOffset now)
    {
        EnsureOpen();
        if (Status != from)
            throw new InvalidOperationException("conversion.lead_step_out_of_order");

        if (to is ConversionLeadStatus.SpaceCreated)
        {
            Close(to, by, now);
            return;
        }

        Status = to;
        ResolvedBy = by;
        ResolvedAtUtc = now;
    }

    // Closed means closed, same rule as PrivacyRequest.Resolve: moving it again would rewrite ResolvedBy/ResolvedAtUtc,
    // destroying the record of who closed the lead and when.
    private void EnsureOpen()
    {
        if (!IsOpen)
            throw new InvalidOperationException("conversion.lead_already_resolved");
    }

    // The contact is kept only for an open lead (DEC-323): closing it is what anonymises it, in the same change, so no
    // path leaves a closed lead holding one. A lead from the earlier form (no Role) was captured with an e-mail address instead
    // of a contact and with a person's name in SpaceName; the owner ruled the same for both (2026-10-26, #7588 3/3): they go
    // with the contact. A lead from the board's form keeps its SpaceName — that is a space's name, not a person's.
    private void Close(ConversionLeadStatus closed, PlatformActorId by, DateTimeOffset now)
    {
        Status = closed;
        ResolvedBy = by;
        ResolvedAtUtc = now;
        Contact = null;
        Email = null;
        if (Role is null)
            SpaceName = string.Empty;
    }

    public void ClearDomainEvents() => _domainEvents.Clear();
}
