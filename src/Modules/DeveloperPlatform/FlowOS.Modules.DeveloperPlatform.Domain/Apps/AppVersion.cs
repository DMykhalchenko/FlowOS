// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.DeveloperPlatform.Domain.Apps;

// The declared scopes never change: a wider set is a new version, and the studio consents to it again.
public sealed class AppVersion
{
    private List<AppScope> _scopes = [];

    public AppRegistrationId AppId { get; private set; }
    public int Number { get; private set; }
    public AppVersionStatus Status { get; private set; }
    public DateTimeOffset SubmittedAt { get; private set; }
    public DateTimeOffset? DecidedAt { get; private set; }
    public DateTimeOffset? DeprecatedAt { get; private set; }
    public string? RejectionReason { get; private set; }

    public IReadOnlyList<AppScope> Scopes => _scopes.AsReadOnly();

    private AppVersion() { }

    internal AppVersion(AppRegistrationId appId, int number, List<AppScope> scopes, AppVersionStatus status, DateTimeOffset now)
    {
        AppId = appId;
        Number = number;
        _scopes = scopes;
        Status = status;
        SubmittedAt = now;
    }

    internal void Approve(DateTimeOffset now)
    {
        Status = AppVersionStatus.Published;
        DecidedAt = now;
    }

    internal void Reject(string reason, DateTimeOffset now)
    {
        Status = AppVersionStatus.Rejected;
        RejectionReason = reason;
        DecidedAt = now;
    }

    internal void Deprecate(DateTimeOffset now)
    {
        Status = AppVersionStatus.Deprecated;
        DeprecatedAt = now;
    }
}
