using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Application.Tenants;

public sealed record SuspendTenantCommand(TenantId TenantId, string Actor, string Reason);
public sealed record ActivateTenantCommand(TenantId TenantId, string Actor);
public sealed record DeactivateTenantCommand(TenantId TenantId, string Actor, string Reason);
public sealed record SetGoogleSignInEnabledCommand(TenantId TenantId, string Actor, bool Enabled);
public sealed record SetFacebookSignInEnabledCommand(TenantId TenantId, string Actor, bool Enabled);
public sealed record UpdateStudioSettingsCommand(
    TenantId TenantId,
    string Actor,
    string? StreetAddress,
    string? AddressLocality,
    string? Telephone,
    string? GoogleBusinessProfileUrl,
    string TimeZoneId,
    double? Latitude,
    double? Longitude);
