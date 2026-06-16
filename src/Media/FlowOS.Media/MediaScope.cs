using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Media;

public enum MediaOwnerKind
{
    Tenant = 0,
    Platform = 1,
}

/// <summary>
/// The owner scope of a media asset, projected into its opaque key so the serving endpoint can
/// derive scope without a <c>MediaAsset</c> index (ADR-0011 §3 — there is no key→owner table for
/// MVP). The key is <c>{t|p}.{ownerId:N}.{random:N}</c>: the owner id tags the scope and the
/// random component keeps the full key non-enumerable (unguessable). The store stays
/// scope-agnostic; only mint/parse and the access policy understand the encoding.
/// </summary>
public readonly record struct MediaScope
{
    private const char Separator = '.';
    private const string TenantPrefix = "t";
    private const string PlatformPrefix = "p";

    public MediaOwnerKind Kind { get; }

    public Guid OwnerId { get; }

    private MediaScope(MediaOwnerKind kind, Guid ownerId)
    {
        Kind = kind;
        OwnerId = ownerId;
    }

    public static MediaScope ForTenant(TenantId tenantId) => new(MediaOwnerKind.Tenant, tenantId.Value);

    public static MediaScope ForPlatform(PlatformActorId actorId) => new(MediaOwnerKind.Platform, actorId.Value);

    public TenantId AsTenantId() => new(OwnerId);

    /// <summary>Mint an opaque key for this scope; <paramref name="random"/> makes it unguessable.</summary>
    public string ToKey(Guid random)
    {
        var prefix = Kind == MediaOwnerKind.Tenant ? TenantPrefix : PlatformPrefix;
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
            case PlatformPrefix:
                scope = ForPlatform(new PlatformActorId(ownerId));
                return true;
            default:
                return false;
        }
    }
}
