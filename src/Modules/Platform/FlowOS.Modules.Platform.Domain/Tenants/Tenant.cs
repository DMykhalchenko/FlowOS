using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Platform.Domain.Tenants;

public sealed class Tenant : IHasDomainEvents
{
    private readonly List<object> _events = [];

    public const string DefaultTimeZoneId = "UTC";

    public TenantId Id { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public string Slug { get; private set; } = string.Empty;
    public TenantStatus Status { get; private set; } = TenantStatus.Active;
    public string TimeZoneId { get; private set; } = DefaultTimeZoneId;
    public string? StreetAddress { get; private set; }
    public string? AddressLocality { get; private set; }
    public string? Telephone { get; private set; }
    public string? GoogleBusinessProfileUrl { get; private set; }
    public bool IsGoogleSignInEnabled { get; private set; } = true;
    public bool IsFacebookSignInEnabled { get; private set; } = true;

    public IReadOnlyCollection<object> DomainEvents => _events.AsReadOnly();


    public void ClearDomainEvents() => _events.Clear();

    private Tenant() { }

    private Tenant(TenantId id, string name, string slug)
    {
        Id = id;
        Name = name;
        Slug = slug;
    }

    public static Tenant Create(TenantId id, string name, string slug)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new InvalidOperationException("tenant.name_required");

        if (string.IsNullOrWhiteSpace(slug))
            throw new InvalidOperationException("tenant.slug_required");

        return new Tenant(id, name.Trim(), slug.Trim().ToLowerInvariant());
    }

    public void Suspend(string actor, string reason, DateTimeOffset now)
    {
        if (Status == TenantStatus.Suspended)
            return;
        if (Status == TenantStatus.Deactivated)
            throw new InvalidOperationException("tenant.already_deactivated");

        Status = TenantStatus.Suspended;
        _events.Add(new TenantSuspended(Id, actor, reason, now));
    }

    public void Activate(string actor, DateTimeOffset now)
    {
        if (Status == TenantStatus.Active)
            return;
        if (Status == TenantStatus.Deactivated)
            throw new InvalidOperationException("tenant.already_deactivated");

        Status = TenantStatus.Active;
        _events.Add(new TenantActivated(Id, actor, now));
    }

    public void Deactivate(string actor, string reason, DateTimeOffset now)
    {
        if (Status == TenantStatus.Deactivated)
            return;

        Status = TenantStatus.Deactivated;
        _events.Add(new TenantDeactivated(Id, actor, reason, now));
    }

    public void UpdateStudioSettings(
        string actor,
        string? streetAddress,
        string? addressLocality,
        string? telephone,
        string? googleBusinessProfileUrl,
        string timeZoneId,
        DateTimeOffset now)
    {
        if (googleBusinessProfileUrl is not null && !IsValidGbpUrl(googleBusinessProfileUrl))
            throw new InvalidOperationException("tenant.invalid_gbp_url");

        if (string.IsNullOrWhiteSpace(timeZoneId) || !TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out _))
            throw new InvalidOperationException("tenant.invalid_timezone");

        string? normalizedTelephone = null;
        if (!string.IsNullOrWhiteSpace(telephone))
        {
            if (!PhoneNumber.TryCreate(telephone, out var parsedPhone))
                throw new InvalidOperationException("tenant.invalid_telephone");
            normalizedTelephone = parsedPhone.Value;
        }

        StreetAddress = NullIfBlank(streetAddress);
        AddressLocality = NullIfBlank(addressLocality);
        Telephone = normalizedTelephone;
        GoogleBusinessProfileUrl = NullIfBlank(googleBusinessProfileUrl);
        TimeZoneId = timeZoneId;

        _events.Add(new StudioSettingsUpdated(Id, actor, now));
    }

    public void SetGoogleSignInEnabled(bool enabled)
    {
        IsGoogleSignInEnabled = enabled;
    }

    public void SetFacebookSignInEnabled(bool enabled)
    {
        IsFacebookSignInEnabled = enabled;
    }

    private static bool IsValidGbpUrl(string url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
            return false;
        return uri.Host.Equals("maps.google.com", StringComparison.OrdinalIgnoreCase)
            || uri.Host.Equals("maps.app.goo.gl", StringComparison.OrdinalIgnoreCase);
    }

    private static string? NullIfBlank(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
