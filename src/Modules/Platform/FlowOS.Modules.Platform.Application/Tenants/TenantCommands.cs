// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Tenants;

namespace FlowOS.Modules.Platform.Application.Tenants;

// #8020 — the edit surface renames an existing studio (name only). The premises wizard does not use this:
// it names the space at Tenant.Create (venues/spec.md:148). Tenant-scoped; no OperatorContext — this is a
// studio editing itself, not a platform operator acting on it. The page-address change is a separate
// command (ChangeTenantSlug), deferred pending the old-slug redirect policy.
public sealed record RenameTenantCommand(TenantId TenantId, string Name);

public sealed record SuspendTenantCommand(TenantId TenantId, OperatorContext Operator, string Reason, SuspensionDisplayReason DisplayReason = SuspensionDisplayReason.NotSpecified);
public sealed record ActivateTenantCommand(TenantId TenantId, OperatorContext Operator, string Reason);
public sealed record DeactivateTenantCommand(TenantId TenantId, OperatorContext Operator, string Reason);
public sealed record SetGoogleSignInEnabledCommand(TenantId TenantId, string Actor, bool Enabled);
public sealed record SetFacebookSignInEnabledCommand(TenantId TenantId, string Actor, bool Enabled);
public sealed record SetTenantBookingGateCommand(TenantId TenantId, DateTimeOffset? BookingOpensAtUtc);

// #5621 — one value per studio, replacing the 24h literal every booking-cancellation call site repeated.
public sealed record SetTenantCancellationWindowCommand(TenantId TenantId, int Hours);

// #4304 — blank clears (same convention as Tenant.SetBillingContactEmail itself).
public sealed record SetBillingContactEmailCommand(TenantId TenantId, string? Email);

// #5447 — blank clears (same convention as SetBillingContactEmailCommand above): a studio that empties
// the field has written nothing, and the front door renders no region rather than an empty one.
public sealed record SetStudioAboutCommand(TenantId TenantId, string? About);

// #7439, DEC-259 — the accent of the space's «Записатися» key as `#rrggbb`; blank goes back to the default colour. A colour the key's text cannot be read on (AA, 4.5 : 1)
// is refused with `TenantAccentContrastException`, which carries the ratio the screen shows.
public sealed record UpdateTenantAccentCommand(TenantId TenantId, string? Hex);

// #5499 — one network per commit, not a batch: this tab's rows each save on the change that leaves them
// (#2648), unlike the practitioner editor's dock-batch form. Blank clears (same convention as the other
// optional Tenant fields above).
public sealed record SetTenantSocialLinkCommand(TenantId TenantId, SocialNetwork Network, string? Value);

// #4086 — a null LogoRef CLEARS the studio's mark. One command for both directions because they are one
// decision made in one control ("this is our logo" / "it is not any more"), and splitting them would put
// the choice of verb on every caller for no invariant's sake.
public sealed record SetTenantLogoCommand(TenantId TenantId, string? LogoRef);

// #5501 — same shape as Practitioner's Add/Remove/ReorderGalleryCommand, mirrored onto Tenant.
public sealed record AddTenantGalleryItemCommand(TenantId TenantId, MediaRef Item);
public sealed record RemoveTenantGalleryItemCommand(TenantId TenantId, string ItemRef);

// D52-P7(3): the whole new order of the gallery — a permutation of what is stored; the first photo is the cover.
public sealed record ReorderTenantGalleryCommand(TenantId TenantId, IReadOnlyList<string> Order);

// D52-G1, DEC-424 — the space cover's point, mirrored from Practitioner's SetCoverFocusCommand.
public sealed record SetTenantCoverFocusCommand(TenantId TenantId, double X, double Y);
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

// D52-P8 (#7444): the address of the space as ONE value — street, city, the clarification after the street (blank clears it) and the pin.
public sealed record ChangeStudioAddressCommand(
    TenantId TenantId,
    string Actor,
    string? StreetAddress,
    string? AddressLocality,
    string? AddressNote,
    GeoCoordinates? Coordinates);

// #10213: the neighbourhood the space's owner picks from the fixed list of the space's city; blank clears it.
public sealed record ChangeStudioDistrictCommand(TenantId TenantId, string Actor, string? DistrictSlug);
