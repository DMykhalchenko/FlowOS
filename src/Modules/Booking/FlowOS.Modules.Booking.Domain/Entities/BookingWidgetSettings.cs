// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Domain.Entities;

// #7249, ADR-0024 — a studio's embeddable booking widget: the sites allowed to frame it, the colour
// of its keys and the order of its first steps. A SINGLETON per tenant, so TenantId is its identity
// (the shape TenantPaymentPolicy has). An absent row reads as "no site declared, default colour,
// discipline first" — and with no site declared the widget renders nowhere, which is the safe default.
public sealed class BookingWidgetSettings : ITenantOwned
{
    public const string OriginDuplicateError = "widget.origin_duplicate";
    public const string OriginLimitError = "widget.origin_limit_reached";
    public const int MaxOrigins = 5;

    private readonly List<string> _origins = [];

    public TenantId TenantId { get; private set; }
    public string ColourHex { get; private set; } = WidgetColour.Default.Hex;
    public WidgetFirstStep FirstStep { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyList<WidgetOrigin> Origins => _origins.ConvertAll(WidgetOrigin.FromStored);
    public WidgetColour Colour => WidgetColour.Parse(ColourHex);

    // Required by EF Core for materialization.
    private BookingWidgetSettings() { }

    private BookingWidgetSettings(TenantId tenantId, DateTimeOffset now)
    {
        TenantId = tenantId;
        UpdatedAt = now;
    }

    public static BookingWidgetSettings Create(TenantId tenantId, DateTimeOffset now) => new(tenantId, now);

    public void AddOrigin(WidgetOrigin origin, DateTimeOffset now)
    {
        if (_origins.Contains(origin.Value))
            throw new InvalidOperationException(OriginDuplicateError);
        if (_origins.Count >= MaxOrigins)
            throw new InvalidOperationException(OriginLimitError);

        _origins.Add(origin.Value);
        UpdatedAt = now;
    }

    // Idempotent: removing a site that is not declared changes nothing.
    public void RemoveOrigin(WidgetOrigin origin, DateTimeOffset now)
    {
        if (_origins.Remove(origin.Value))
            UpdatedAt = now;
    }

    public void SetColour(WidgetColour colour, DateTimeOffset now)
    {
        ColourHex = colour.Hex;
        UpdatedAt = now;
    }

    public void SetFirstStep(WidgetFirstStep firstStep, DateTimeOffset now)
    {
        FirstStep = firstStep;
        UpdatedAt = now;
    }
}
