// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Application.DeveloperConsole;
using FlowOS.Modules.DeveloperPlatform.Application.Misconduct;
using FlowOS.Modules.DeveloperPlatform.Domain.Access;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;

namespace FlowOS.Web.DeveloperPlatform;

// Resolved per operation from a fresh scope (ADR-0014).
public sealed class DeveloperConsoleClient(IServiceScopeFactory scopes) : IDeveloperConsoleClient
{
    public Task<DeveloperConsoleView?> ReadAsync(Guid actorId, CancellationToken cancellationToken) =>
        RunAsync<ReadDeveloperConsoleHandler, DeveloperConsoleView?>(h => h.HandleAsync(new PlatformActorId(actorId), cancellationToken));

    public Task RegisterAsync(Guid actorId, string displayName, CancellationToken cancellationToken) =>
        RunAsync<RegisterDeveloperHandler>(h => h.HandleAsync(new PlatformActorId(actorId), displayName, cancellationToken));

    public Task SetSuspendedAsync(Guid actorId, bool suspended, CancellationToken cancellationToken) =>
        RunAsync<SetDeveloperSelfSuspensionHandler>(h => h.HandleAsync(new PlatformActorId(actorId), suspended, cancellationToken));

    public Task<AppRegistrationId> RegisterAppAsync(Guid actorId, string name, CancellationToken cancellationToken) =>
        RunAsync<RegisterAppHandler, AppRegistrationId>(h => h.HandleAsync(new PlatformActorId(actorId), name, cancellationToken));

    public Task SetRedirectUriAsync(Guid actorId, AppRegistrationId appId, string url, CancellationToken cancellationToken) =>
        RunAsync<SetAppRedirectUriHandler>(h => h.HandleAsync(new PlatformActorId(actorId), appId, url, cancellationToken));

    public Task SetWebhookUrlAsync(Guid actorId, AppRegistrationId appId, string? url, CancellationToken cancellationToken) =>
        RunAsync<SetAppWebhookUrlHandler>(h => h.HandleAsync(new PlatformActorId(actorId), appId, url, cancellationToken));

    public Task<string> IssueSecretAsync(Guid actorId, AppRegistrationId appId, CancellationToken cancellationToken) =>
        RunAsync<IssueAppClientSecretHandler, string>(h => h.HandleAsync(new PlatformActorId(actorId), appId, cancellationToken));

    public Task RetireSecretAsync(Guid actorId, AppRegistrationId appId, AppClientSecretId secretId, CancellationToken cancellationToken) =>
        RunAsync<RetireAppClientSecretHandler>(h => h.HandleAsync(new PlatformActorId(actorId), appId, secretId, cancellationToken));

    public Task AddVersionAsync(Guid actorId, AppRegistrationId appId, IReadOnlyCollection<AppScope> requested, CancellationToken cancellationToken) =>
        RunAsync<AddAppVersionHandler>(h => h.HandleAsync(new PlatformActorId(actorId), appId, requested, cancellationToken));

    public Task SetVisibilityAsync(Guid actorId, AppRegistrationId appId, AppVisibility visibility, CancellationToken cancellationToken) =>
        RunAsync<SetAppVisibilityHandler>(h => h.HandleAsync(new PlatformActorId(actorId), appId, visibility, cancellationToken));

    public Task DeprecateVersionAsync(Guid actorId, AppRegistrationId appId, int number, CancellationToken cancellationToken) =>
        RunAsync<DeprecateAppVersionHandler>(h => h.HandleAsync(new PlatformActorId(actorId), appId, number, cancellationToken));

    public Task RespondAsync(Guid actorId, AppMisconductReportId reportId, string text, CancellationToken cancellationToken) =>
        RunAsync<RespondToAppReportHandler>(h => h.HandleAsync(new PlatformActorId(actorId), reportId, text, cancellationToken));

    private async Task RunAsync<THandler>(Func<THandler, Task> call) where THandler : notnull
    {
        await using var scope = scopes.CreateAsyncScope();
        await call(scope.ServiceProvider.GetRequiredService<THandler>()).ConfigureAwait(false);
    }

    private async Task<TResult> RunAsync<THandler, TResult>(Func<THandler, Task<TResult>> call) where THandler : notnull
    {
        await using var scope = scopes.CreateAsyncScope();
        return await call(scope.ServiceProvider.GetRequiredService<THandler>()).ConfigureAwait(false);
    }
}
