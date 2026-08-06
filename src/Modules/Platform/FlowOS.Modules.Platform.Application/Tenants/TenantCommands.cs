using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Application.Tenants;

public sealed record SuspendTenantCommand(TenantId TenantId, string Actor, string Reason);
public sealed record ActivateTenantCommand(TenantId TenantId, string Actor);
public sealed record DeactivateTenantCommand(TenantId TenantId, string Actor, string Reason);
public sealed record SetGoogleSignInEnabledCommand(TenantId TenantId, string Actor, bool Enabled);
public sealed record SetFacebookSignInEnabledCommand(TenantId TenantId, string Actor, bool Enabled);
public sealed record SetTenantBookingGateCommand(TenantId TenantId, DateTimeOffset? BookingOpensAtUtc);
public sealed record UpdateStudioSettingsCommand(
    TenantId TenantId,
    string Actor,
    string? StreetAddress,
    string? AddressLocality,
    string? Telephone,
    string? GoogleBusinessProfileUrl,
    string TimeZoneId,
    // Still required, not defaulted (#3519): three call sites would otherwise silently wipe a stored
    // pair by omitting it. `GeoCoordinates.CreateOptional` is how a caller holding two loose halves
    // gets one of these.
    GeoCoordinates? Coordinates);
