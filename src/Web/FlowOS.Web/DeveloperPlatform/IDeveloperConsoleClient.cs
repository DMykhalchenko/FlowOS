// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Application.DeveloperConsole;
using FlowOS.Modules.DeveloperPlatform.Domain.Access;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;

namespace FlowOS.Web.DeveloperPlatform;

// The developer console of one person (#13019). Every call is made in the signed-in person's own name.
public interface IDeveloperConsoleClient
{
    // Null: the person has not registered as a developer.
    Task<DeveloperConsoleView?> ReadAsync(Guid actorId, CancellationToken cancellationToken);

    Task RegisterAsync(Guid actorId, string displayName, CancellationToken cancellationToken);

    Task SetSuspendedAsync(Guid actorId, bool suspended, CancellationToken cancellationToken);

    Task<AppRegistrationId> RegisterAppAsync(Guid actorId, string name, CancellationToken cancellationToken);

    Task SetRedirectUriAsync(Guid actorId, AppRegistrationId appId, string url, CancellationToken cancellationToken);

    Task SetWebhookUrlAsync(Guid actorId, AppRegistrationId appId, string? url, CancellationToken cancellationToken);

    Task<string> IssueSecretAsync(Guid actorId, AppRegistrationId appId, CancellationToken cancellationToken);

    Task RetireSecretAsync(Guid actorId, AppRegistrationId appId, AppClientSecretId secretId, CancellationToken cancellationToken);

    Task AddVersionAsync(Guid actorId, AppRegistrationId appId, IReadOnlyCollection<AppScope> scopes, CancellationToken cancellationToken);

    Task SetVisibilityAsync(Guid actorId, AppRegistrationId appId, AppVisibility visibility, CancellationToken cancellationToken);

    Task DeprecateVersionAsync(Guid actorId, AppRegistrationId appId, int number, CancellationToken cancellationToken);

    Task RespondAsync(Guid actorId, AppMisconductReportId reportId, string text, CancellationToken cancellationToken);
}
