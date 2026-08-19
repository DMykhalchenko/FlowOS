// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Media;

public enum MediaOwnerKind
{
    Tenant = 0,
    Platform = 1,
    PublicTenant = 2,
}

/// <summary>
/// The owner scope of a media asset, projected into its opaque key so the serving endpoint can
/// derive scope without a <c>MediaAsset</c> index (ADR-0011 §3 — there is no key→owner table for
/// MVP). The key is <c>{t|p|u}.{ownerId:N}.{random:N}</c>: the owner id tags the scope and the
/// random component keeps the full key non-enumerable (unguessable). The store stays
/// scope-agnostic; only mint/parse and the access policy understand the encoding.
/// </summary>
public readonly record struct MediaScope
{
    private const char Separator = '.';
    private const string TenantPrefix = "t";
    private const string PlatformPrefix = "p";
    private const string PublicTenantPrefix = "u";

    public MediaOwnerKind Kind { get; }

    public Guid OwnerId { get; }

    private MediaScope(MediaOwnerKind kind, Guid ownerId)
    {
        Kind = kind;
        OwnerId = ownerId;
    }

    public static MediaScope ForTenant(TenantId tenantId) => new(MediaOwnerKind.Tenant, tenantId.Value);

    public static MediaScope ForPlatform(PlatformActorId actorId) => new(MediaOwnerKind.Platform, actorId.Value);

    /// <summary>
    /// A tenant-owned asset the tenant has intentionally published for anonymous viewing (e.g. the
    /// studio's public logo). Ownership (billing, cascade-delete-on-offboarding) stays tenant-scoped
    /// exactly like <see cref="ForTenant"/> — only <em>readability</em> differs: unlike
    /// <see cref="MediaOwnerKind.Tenant"/>, it is never denied for lacking a matching tenant claim
    /// (ADR-0011 §3 addendum). Use only for asset kinds confirmed to be rendered on an
    /// <c>[AllowAnonymous]</c> surface — everything else stays <see cref="ForTenant"/>.
    /// </summary>
    public static MediaScope ForPublicTenant(TenantId tenantId) => new(MediaOwnerKind.PublicTenant, tenantId.Value);

    public TenantId AsTenantId() => new(OwnerId);

    /// <summary>Mint an opaque key for this scope; <paramref name="random"/> makes it unguessable.</summary>
    public string ToKey(Guid random)
    {
        var prefix = Kind switch
        {
            MediaOwnerKind.Tenant => TenantPrefix,
            MediaOwnerKind.PublicTenant => PublicTenantPrefix,
            _ => PlatformPrefix,
        };
        return string.Join(Separator, prefix, OwnerId.ToString("N"), random.ToString("N"));
    }

    /// <summary>Recover the owner scope tagged into a key, or <c>false</c> for an unrecognised key.</summary>
    public static bool TryFromKey(string key, out MediaScope scope)
    {
        scope = default;
        if (string.IsNullOrWhiteSpace(key))
            return false;

        var parts = key.Split(Separator);
        if (parts.Length != 3
            || !Guid.TryParseExact(parts[1], "N", out var ownerId)
            || !Guid.TryParseExact(parts[2], "N", out _))
            return false;

        switch (parts[0])
        {
            case TenantPrefix:
                scope = ForTenant(new TenantId(ownerId));
                return true;
            case PublicTenantPrefix:
                scope = ForPublicTenant(new TenantId(ownerId));
                return true;
            case PlatformPrefix:
                scope = ForPlatform(new PlatformActorId(ownerId));
                return true;
            default:
                return false;
        }
    }
}
