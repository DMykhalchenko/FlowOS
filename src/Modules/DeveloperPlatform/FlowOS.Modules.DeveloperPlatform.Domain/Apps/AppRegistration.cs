// SPDX-License-Identifier: Apache-2.0
using System.Text;
using System.Security.Cryptography;
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Net;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Domain.Access;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Events;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Apps;

// One published app serves many studios, so it belongs to its developer, never to a studio (DEC-114).
public sealed class AppRegistration : IPlatformOwned, IHasDomainEvents
{
    public const int NameMaxLength = 80;
    public const int ReasonMaxLength = 500;
    public const int WebhookUrlMaxLength = 500;

    private readonly List<AppVersion> _versions = [];
    public const int MaxActiveSecrets = 2;

    private readonly List<AppClientSecret> _secrets = [];
    private readonly List<object> _domainEvents = [];

    public AppRegistrationId Id { get; private set; }
    public DeveloperAccountId DeveloperId { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public AppVisibility Visibility { get; private set; }
    public DateTimeOffset RegisteredAt { get; private set; }

    // One address for every studio (owner ruling 2026-12-14). Null: the app takes no webhooks.
    public string? WebhookUrl { get; private set; }

    // Moves on every change, so the row version also guards a change that only touches a version row.
    public DateTimeOffset UpdatedAt { get; private set; }

    // Where the consent page sends the studio back with the code; matched exactly (ADR-0028 §3). Null: the app cannot be installed through it.
    public string? RedirectUri { get; private set; }

    public IReadOnlyList<AppClientSecret> Secrets => _secrets.AsReadOnly();

    // Set by a security report or an upheld review (misconduct spec §4): while set, no studio installs the app.
    public DateTimeOffset? HeldAt { get; private set; }

    public IReadOnlyList<AppVersion> Versions => _versions.AsReadOnly();
    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();
    public void ClearDomainEvents() => _domainEvents.Clear();

    private AppRegistration() { }

    public static AppRegistration Register(DeveloperAccount developer, string name, DateTimeOffset now)
    {
        RefuseSuspended(developer);
        var text = name.Trim();
        if (text.Length is 0 or > NameMaxLength)
            throw new InvalidOperationException("developer_platform.app_name_invalid");

        return new AppRegistration
        {
            Id = AppRegistrationId.New(),
            DeveloperId = developer.Id,
            ActorId = developer.ActorId,
            Name = text,
            Visibility = AppVisibility.Private,
            RegisteredAt = now,
            UpdatedAt = now,
        };
    }

    public int SubmitForReview(DeveloperAccount developer, IReadOnlyCollection<AppScope> scopes, DateTimeOffset now)
    {
        var version = AddVersion(developer, scopes, AppVersionStatus.PendingReview, now);
        _domainEvents.Add(new AppRegistrationSubmitted(Id, ActorId, version, now));
        return version;
    }

    // Owner ruling 2026-12-14: a developer publishes alone only a private app without the full client read.
    public int PublishSelfService(DeveloperAccount developer, IReadOnlyCollection<AppScope> scopes, DateTimeOffset now)
    {
        if (Visibility == AppVisibility.Public || scopes.Contains(AppScope.ClientReadFull))
            throw new InvalidOperationException("developer_platform.review_required");

        var version = AddVersion(developer, scopes, AppVersionStatus.Published, now);
        _domainEvents.Add(new AppVersionPublished(Id, ActorId, version, now));
        return version;
    }

    // No suspended-developer check here or in Reject: the decision is the operator's, who sees the account.
    public void Approve(int number, PlatformActorId operatorId, string reason, DateTimeOffset now)
    {
        var version = Pending(number);
        var why = reason.Trim();
        if (why.Length is 0 or > ReasonMaxLength)
            throw new InvalidOperationException("developer_platform.operator_reason_invalid");

        version.Approve(now);
        UpdatedAt = now;
        _domainEvents.Add(new AppSubmissionApproved(Id, ActorId, number, operatorId, why, now));
        _domainEvents.Add(new AppVersionPublished(Id, ActorId, number, now));
    }

    // The reason of a rejection is stored: the developer reads it.
    public void Reject(int number, PlatformActorId operatorId, string reason, DateTimeOffset now)
    {
        var version = Pending(number);
        var text = reason.Trim();
        if (text.Length is 0 or > ReasonMaxLength)
            throw new InvalidOperationException("developer_platform.rejection_reason_invalid");

        version.Reject(text, now);
        UpdatedAt = now;
        _domainEvents.Add(new AppSubmissionRejected(Id, ActorId, number, operatorId, text, now));
    }

    public void Deprecate(int number, DateTimeOffset now)
    {
        var version = Find(number);
        if (version.Status == AppVersionStatus.Deprecated)
            return;
        if (version.Status != AppVersionStatus.Published)
            throw new InvalidOperationException("developer_platform.version_not_published");

        version.Deprecate(now);
        UpdatedAt = now;
        _domainEvents.Add(new AppVersionDeprecated(Id, ActorId, number, now));
    }

    public void SetVisibility(AppVisibility visibility, DateTimeOffset now)
    {
        if (Visibility == visibility)
            return;
        // Every version a public app offers has passed review.
        var published = _versions.Where(v => v.Status == AppVersionStatus.Published).ToList();
        if (visibility == AppVisibility.Public && (published.Count == 0 || published.Any(v => v.DecidedAt is null)))
            throw new InvalidOperationException("developer_platform.review_required");

        Visibility = visibility;
        UpdatedAt = now;
        _domainEvents.Add(new AppVisibilityChanged(Id, ActorId, visibility, now));
    }

    public void SetWebhookUrl(DeveloperAccount developer, string? url, DateTimeOffset now)
    {
        if (developer.Id != DeveloperId)
            throw new InvalidOperationException("developer_platform.app_not_owned");
        RefuseSuspended(developer);
        var text = string.IsNullOrWhiteSpace(url) ? null : url.Trim();
        if (text is not null && (text.Length > WebhookUrlMaxLength || !PublicEndpointPolicy.IsAcceptableEndpoint(text)))
            throw new InvalidOperationException("developer_platform.webhook_url_invalid");

        WebhookUrl = text;
        UpdatedAt = now;
    }

    // Both write the app even when the hold does not change: its row version is what stops a release racing a new security report or another decision.
    public void SetRedirectUri(DeveloperAccount developer, string url, DateTimeOffset now)
    {
        RequireOwner(developer);
        var text = url?.Trim() ?? string.Empty;
        if (text.Length > WebhookUrlMaxLength || !Uri.TryCreate(text, UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps || uri.Fragment.Length > 0 || uri.UserInfo.Length > 0)
            throw new InvalidOperationException("developer_platform.redirect_uri_invalid");

        RedirectUri = text;
        UpdatedAt = now;
    }

    // The plain value is returned once and never kept. Two may be active, so a developer changes them with no downtime.
    public (AppClientSecretId Id, string Value) IssueSecret(DeveloperAccount developer, DateTimeOffset now)
    {
        RequireOwner(developer);
        if (_secrets.Count(s => s.RetiredAt is null) >= MaxActiveSecrets)
            throw new InvalidOperationException("developer_platform.client_secret_limit");

        var value = OpaqueSecret.New(OpaqueSecret.ClientSecretPrefix);
        var secret = new AppClientSecret(Id, value.Hash, now);
        _secrets.Add(secret);
        UpdatedAt = now;
        return (secret.Id, value.Value);
    }

    public void RetireSecret(DeveloperAccount developer, AppClientSecretId id, DateTimeOffset now)
    {
        if (developer.Id != DeveloperId)
            throw new InvalidOperationException("developer_platform.app_not_owned");
        var secret = _secrets.Find(s => s.Id == id)
            ?? throw new InvalidOperationException("developer_platform.client_secret_not_found");

        secret.Retire(now);
        UpdatedAt = now;
    }

    public bool AcceptsSecret(string value)
    {
        var hash = OpaqueSecret.HashOf(value ?? string.Empty);
        return _secrets.Exists(s => s.RetiredAt is null && CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(s.Hash), Encoding.ASCII.GetBytes(hash)));
    }

    private void RequireOwner(DeveloperAccount developer)
    {
        if (developer.Id != DeveloperId)
            throw new InvalidOperationException("developer_platform.app_not_owned");
        RefuseSuspended(developer);
    }

    internal void Hold(DateTimeOffset now)
    {
        HeldAt ??= now;
        UpdatedAt = now;
    }

    internal void ReleaseHold(DateTimeOffset now)
    {
        HeldAt = null;
        UpdatedAt = now;
    }

    private int AddVersion(
        DeveloperAccount developer, IReadOnlyCollection<AppScope> scopes, AppVersionStatus status, DateTimeOffset now)
    {
        if (developer.Id != DeveloperId)
            throw new InvalidOperationException("developer_platform.app_not_owned");
        RefuseSuspended(developer);
        if (scopes.Count == 0 || scopes.Any(s => !Enum.IsDefined(s)))
            throw new InvalidOperationException("developer_platform.scopes_invalid");
        if (_versions.Any(v => v.Status == AppVersionStatus.PendingReview))
            throw new InvalidOperationException("developer_platform.version_pending");

        var number = _versions.Count == 0 ? 1 : _versions.Max(v => v.Number) + 1;
        _versions.Add(new AppVersion(Id, number, [.. scopes.Distinct().Order()], status, now));
        UpdatedAt = now;
        return number;
    }

    private AppVersion Pending(int number)
    {
        var version = Find(number);
        return version.Status == AppVersionStatus.PendingReview
            ? version
            : throw new InvalidOperationException("developer_platform.version_not_pending");
    }

    private AppVersion Find(int number) =>
        _versions.FirstOrDefault(v => v.Number == number)
        ?? throw new InvalidOperationException("developer_platform.version_not_found");

    private static void RefuseSuspended(DeveloperAccount developer)
    {
        if (developer.IsSuspended)
            throw new InvalidOperationException("developer_platform.account_suspended");
    }
}
