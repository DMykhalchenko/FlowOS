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
    public ConversionLeadStatus Status { get; private set; }
    public PlatformActorId? ResolvedBy { get; private set; }
    public DateTimeOffset? ResolvedAtUtc { get; private set; }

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
    /// An operator got in touch with this lead — recorded so the lead stops reading as waiting.
    /// </summary>
    public void Answer(PlatformActorId resolvedBy, DateTimeOffset now) => Resolve(ConversionLeadStatus.Answered, resolvedBy, now);

    /// <summary>
    /// An operator decided this lead needs no reply — recorded, not deleted, so the row stays the audit
    /// trail of what happened to it.
    /// </summary>
    public void Dismiss(PlatformActorId resolvedBy, DateTimeOffset now) => Resolve(ConversionLeadStatus.Dismissed, resolvedBy, now);

    private void Resolve(ConversionLeadStatus terminal, PlatformActorId resolvedBy, DateTimeOffset now)
    {
        // Terminal means terminal, same rule as PrivacyRequest.Resolve: re-resolving would rewrite
        // ResolvedBy/ResolvedAtUtc, destroying the record of who acted on the lead and when.
        if (Status is not ConversionLeadStatus.Unanswered)
            throw new InvalidOperationException("conversion.lead_already_resolved");

        Status = terminal;
        ResolvedBy = resolvedBy;
        ResolvedAtUtc = now;
    }

    public void ClearDomainEvents() => _domainEvents.Clear();
}
