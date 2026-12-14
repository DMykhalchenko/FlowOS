// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Events;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Access;

// ADR-0028 §1–§2: an opaque token of one installation. A refresh token is used once; the tokens that follow from one consent share a family.
public sealed class ApiToken : ITenantOwned, IHasDomainEvents
{
    public static readonly TimeSpan AccessLifetime = TimeSpan.FromHours(1);
    public static readonly TimeSpan RefreshLifetime = TimeSpan.FromDays(30);

    private readonly List<object> _domainEvents = [];

    public ApiTokenId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public AppRegistrationId AppId { get; private set; }
    public AppInstallationId InstallationId { get; private set; }
    public Guid FamilyId { get; private set; }
    public ApiTokenKind Kind { get; private set; }
    public string Hash { get; private set; } = string.Empty;
    public DateTimeOffset ExpiresAt { get; private set; }
    public DateTimeOffset? RotatedAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();
    public void ClearDomainEvents() => _domainEvents.Clear();

    private ApiToken() { }

    // familyId: a new one when a code is redeemed, the old one on a refresh.
    public static (ApiToken Token, string Value) Issue(
        TenantAppInstallation installation, ApiTokenKind kind, Guid familyId, DateTimeOffset now)
    {
        if (!installation.IsLive)
            throw new InvalidOperationException("developer_platform.installation_revoked");

        var access = kind == ApiTokenKind.Access;
        var secret = OpaqueSecret.New(access ? OpaqueSecret.AccessPrefix : OpaqueSecret.RefreshPrefix);
        var token = new ApiToken
        {
            Id = ApiTokenId.New(),
            TenantId = installation.TenantId,
            AppId = installation.AppId,
            InstallationId = installation.Id,
            FamilyId = familyId,
            Kind = kind,
            Hash = secret.Hash,
            ExpiresAt = now + (access ? AccessLifetime : RefreshLifetime),
        };
        return (token, secret.Value);
    }

    public bool IsUsableAt(DateTimeOffset now) => RotatedAt is null && now < ExpiresAt;

    // False: this refresh token was used before, so it is taken as stolen and the caller removes the whole family.
    public bool TryRotate(AppRegistrationId appId, DateTimeOffset now)
    {
        if (Kind != ApiTokenKind.Refresh || appId != AppId || now >= ExpiresAt)
            throw new InvalidOperationException("developer_platform.grant_invalid");
        if (RotatedAt is not null)
        {
            _domainEvents.Add(new ApiRefreshTokenReused(InstallationId, TenantId, AppId, FamilyId, now));
            return false;
        }

        RotatedAt = now;
        return true;
    }
}
