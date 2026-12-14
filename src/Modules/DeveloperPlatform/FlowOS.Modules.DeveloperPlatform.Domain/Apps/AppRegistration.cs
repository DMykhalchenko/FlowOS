// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Events;

namespace FlowOS.Modules.DeveloperPlatform.Domain.Apps;

// One published app serves many studios, so it belongs to its developer, never to a studio (DEC-114).
public sealed class AppRegistration : IPlatformOwned, IHasDomainEvents
{
    public const int NameMaxLength = 80;
    public const int ReasonMaxLength = 500;

    private readonly List<AppVersion> _versions = [];
    private readonly List<object> _domainEvents = [];

    public AppRegistrationId Id { get; private set; }
    public DeveloperAccountId DeveloperId { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public string Name { get; private set; } = string.Empty;
    public AppVisibility Visibility { get; private set; }
    public DateTimeOffset RegisteredAt { get; private set; }

    // Moves on every change, so the row version also guards a change that only touches a version row.
    public DateTimeOffset UpdatedAt { get; private set; }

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

    public int PublishSelfService(DeveloperAccount developer, IReadOnlyCollection<AppScope> scopes, DateTimeOffset now)
    {
        var version = AddVersion(developer, scopes, AppVersionStatus.Published, now);
        _domainEvents.Add(new AppVersionPublished(Id, ActorId, version, now));
        return version;
    }

    public void Approve(int number, DateTimeOffset now)
    {
        var version = Pending(number);
        version.Approve(now);
        UpdatedAt = now;
        _domainEvents.Add(new AppSubmissionApproved(Id, ActorId, number, now));
        _domainEvents.Add(new AppVersionPublished(Id, ActorId, number, now));
    }

    public void Reject(int number, string reason, DateTimeOffset now)
    {
        var version = Pending(number);
        var text = reason.Trim();
        if (text.Length is 0 or > ReasonMaxLength)
            throw new InvalidOperationException("developer_platform.rejection_reason_invalid");

        version.Reject(text, now);
        UpdatedAt = now;
        _domainEvents.Add(new AppSubmissionRejected(Id, ActorId, number, now));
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

        Visibility = visibility;
        UpdatedAt = now;
        _domainEvents.Add(new AppVisibilityChanged(Id, ActorId, visibility, now));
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
