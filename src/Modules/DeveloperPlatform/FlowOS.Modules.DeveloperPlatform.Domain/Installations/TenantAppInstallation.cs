// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Events;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Installations;

// One studio's consent to one app (DEC-114). Who consented and who revoked is in the events: they are the audit trail.
// The webhook signing secret is derived per installation, so nothing secret is kept here.
public sealed class TenantAppInstallation : ITenantOwned, IHasDomainEvents
{
    private List<AppScope> _scopes = [];
    private readonly List<object> _domainEvents = [];

    public AppInstallationId Id { get; private set; }
    public TenantId TenantId { get; private set; }
    public AppRegistrationId AppId { get; private set; }
    public int VersionNumber { get; private set; }
    public DateTimeOffset InstalledAt { get; private set; }
    public DateTimeOffset ConsentedAt { get; private set; }
    public DateTimeOffset? RevokedAt { get; private set; }
    public AppRevocationKind? RevocationKind { get; private set; }

    public bool IsLive => RevokedAt is null;
    public IReadOnlyList<AppScope> Scopes => _scopes.AsReadOnly();
    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();
    public void ClearDomainEvents() => _domainEvents.Clear();

    private TenantAppInstallation() { }

    // developerManagesStudio: the person behind the developer account is an owner or administrator of this studio.
    public static TenantAppInstallation Install(
        TenantId tenantId, AppRegistration app, DeveloperAccount developer, bool developerManagesStudio,
        int versionNumber, IReadOnlyCollection<AppScope> consented, PlatformActorId actorId, DateTimeOffset now)
    {
        var scopes = Consented(app, developer, developerManagesStudio, versionNumber, consented);
        var installation = new TenantAppInstallation
        {
            Id = AppInstallationId.New(),
            TenantId = tenantId,
            AppId = app.Id,
            VersionNumber = versionNumber,
            InstalledAt = now,
            ConsentedAt = now,
            _scopes = scopes,
        };
        installation._domainEvents.Add(new TenantAppInstalled(
            installation.Id, tenantId, app.Id, versionNumber, [.. scopes], actorId, now));
        return installation;
    }

    public void GrantScopeConsent(
        AppRegistration app, DeveloperAccount developer, bool developerManagesStudio,
        int versionNumber, IReadOnlyCollection<AppScope> consented, PlatformActorId actorId, DateTimeOffset now)
    {
        if (!IsLive)
            throw new InvalidOperationException("developer_platform.installation_revoked");
        if (app.Id != AppId || versionNumber <= VersionNumber)
            throw new InvalidOperationException("developer_platform.consent_invalid");

        _scopes = Consented(app, developer, developerManagesStudio, versionNumber, consented);
        VersionNumber = versionNumber;
        ConsentedAt = now;
        _domainEvents.Add(new TenantAppScopeConsentGranted(Id, TenantId, AppId, versionNumber, [.. _scopes], actorId, now));
    }

    public void Uninstall(PlatformActorId actorId, DateTimeOffset now)
    {
        if (!IsLive)
            return;

        Revoke(AppRevocationKind.Uninstalled, now);
        _domainEvents.Add(new TenantAppUninstalled(Id, TenantId, AppId, actorId, now));
    }

    public void ForceRevoke(DateTimeOffset now)
    {
        if (!IsLive)
            return;

        Revoke(AppRevocationKind.Forced, now);
        _domainEvents.Add(new TenantAppForceRevoked(Id, TenantId, AppId, now));
    }

    private void Revoke(AppRevocationKind kind, DateTimeOffset now)
    {
        RevokedAt = now;
        RevocationKind = kind;
    }

    private static List<AppScope> Consented(
        AppRegistration app, DeveloperAccount developer, bool developerManagesStudio,
        int versionNumber, IReadOnlyCollection<AppScope> consented)
    {
        if (developer.Id != app.DeveloperId)
            throw new InvalidOperationException("developer_platform.app_not_owned");
        if (developer.IsSuspended)
            throw new InvalidOperationException("developer_platform.account_suspended");
        if (app.HeldAt is not null)
            throw new InvalidOperationException("developer_platform.app_held");
        // Owner ruling 2026-12-14: a private app is installed only by a studio its developer manages.
        if (app.Visibility == AppVisibility.Private && !developerManagesStudio)
            throw new InvalidOperationException("developer_platform.app_private");

        var version = app.Versions.FirstOrDefault(v => v.Number == versionNumber)
            ?? throw new InvalidOperationException("developer_platform.version_not_found");
        if (version.Status != AppVersionStatus.Published)
            throw new InvalidOperationException("developer_platform.version_not_published");
        if (consented.Count == 0 || consented.Any(s => !version.Scopes.Contains(s)))
            throw new InvalidOperationException("developer_platform.consent_invalid");

        return [.. consented.Distinct().Order()];
    }
}
