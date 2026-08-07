using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Platform.Domain.Conversion;

// A public, unauthenticated lead captured by the locale-density conversion form (#2635): a practitioner
// in a city where FlowOS has no density yet, keyed on city, so coverage-map expansion can reach out when
// density is near (docs/ui/components/ConversionForm/spec.md; growth-and-external-integrations.md
// §Coverage map). NOT a studio sales lead or a «request access» form — that motion was retired by #1410.
//
// Platform-scoped but ACTOR-LESS: deliberately NOT IPlatformOwned. There is no PlatformActorId because the
// visitor has no account — that is the whole point (their locale has no studio, and they are not converting
// toward one). It carries no TenantId for the same reason: the locale has no tenant yet. This is the same
// marker-less shape as Tenant in this module (an aggregate that owns neither an actor nor a tenant).
public sealed class ConversionLead : IHasDomainEvents
{
    // Column caps, enforced here AND used by the EF mapping so the two never drift. A public,
    // unauthenticated POST is exactly where an over-length value arrives, and without a domain guard it
    // would only surface as a DbUpdateException (22001) at SaveChanges — a 500, not a field error.
    public const int MaxNameLength = 200;
    public const int MaxEmailLength = 256;
    public const int MaxCityLength = 200;
    public const int MaxDisciplineLength = 100;

    private readonly List<object> _domainEvents = [];

    public ConversionLeadId Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public Email Email { get; private set; }
    public string City { get; private set; } = string.Empty;
    public string? Discipline { get; private set; }
    public AttributionInfo? Attribution { get; private set; }
    public DateTimeOffset SubmittedAtUtc { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    private ConversionLead() { }

    private ConversionLead(
        ConversionLeadId id,
        string name,
        Email email,
        string city,
        string? discipline,
        AttributionInfo? attribution,
        DateTimeOffset now)
    {
        Id = id;
        Name = name;
        Email = email;
        City = city;
        Discipline = discipline;
        Attribution = attribution;
        SubmittedAtUtc = now;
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

        if (!Email.TryCreate(email, out var parsedEmail))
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
            ConversionLeadId.New(), trimmedName, parsedEmail, trimmedCity, normalizedDiscipline, attribution, now);

        lead._domainEvents.Add(new ConversionLeadCaptured(
            lead.Id, trimmedName, parsedEmail, trimmedCity, normalizedDiscipline, now));
        return lead;
    }

    public void ClearDomainEvents() => _domainEvents.Clear();
}
