// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Infrastructure.Signing;

// #4361 (DEC-089) — key custody lives in configuration (host secrets / SOPS-encrypted env at deploy
// time), not in the database, matching the existing Auth:Jwt:SigningKey convention (FlowJwtDefaults).
// Rotation is a config edit, not a migration: add a new entry, point ActiveKeyId at it, and blank the
// retired entry's PrivateKeyPem (keep PublicKeyPem) so signatures it already issued stay verifiable.
public sealed class PlatformSigningOptions
{
    public string? ActiveKeyId { get; set; }

    public List<PlatformSigningKeyOptions> Keys { get; set; } = [];
}

public sealed class PlatformSigningKeyOptions
{
    public string Id { get; set; } = "";

    // Absent/blank for a retired key — it can still verify (PublicKeyPem) but can no longer sign.
    public string? PrivateKeyPem { get; set; }

    public string PublicKeyPem { get; set; } = "";
}
