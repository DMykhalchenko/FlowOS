// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.DeveloperPlatform.Application.Operator;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Platform;

// Each call resolves from its own DI child scope, never the circuit's (ADR-0014).
public sealed class PlatformAppsAdminClient(IServiceScopeFactory scopeFactory) : IPlatformAppsAdminClient
{
    public async Task<IReadOnlyList<OperatorVersionRow>> ListPendingVersionsAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<ListVersionsForOperatorHandler>()
            .HandleAsync(cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(ToRow)];
    }

    public Task<string?> ApproveVersionAsync(OperatorContext @operator, Guid appId, int number, string reason, CancellationToken cancellationToken) =>
        ActAsync<ApproveAppVersionHandler>(h => h.HandleAsync(@operator, new AppRegistrationId(appId), number, reason, cancellationToken));

    public Task<string?> RejectVersionAsync(OperatorContext @operator, Guid appId, int number, string reason, CancellationToken cancellationToken) =>
        ActAsync<RejectAppVersionHandler>(h => h.HandleAsync(@operator, new AppRegistrationId(appId), number, reason, cancellationToken));

    public async Task<IReadOnlyList<OperatorReportRow>> ListReportsAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<ListReportsForOperatorHandler>()
            .HandleAsync(cancellationToken).ConfigureAwait(false);
        var studios = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
        var result = new List<OperatorReportRow>();
        foreach (var r in rows)
        {
            var studio = r.FiledByStudioId is { } id
                ? (await studios.FindAsync(new TenantId(id), cancellationToken).ConfigureAwait(false))?.Name ?? string.Empty
                : null;
            result.Add(new OperatorReportRow(
                r.Id.Value, r.AppId.Value, r.AppName, r.DeveloperName, r.Category == AppMisconductCategory.Security, r.Description,
                studio, r.FiledAt, r.Response, r.RespondedAt));
        }

        return result;
    }

    public Task<string?> FileReportAsync(
        OperatorContext @operator, Guid appId, bool security, string description, CancellationToken cancellationToken) =>
        ActAsync<FileAppReportHandler>(h => h.HandleAsync(
            @operator,
            new AppRegistrationId(appId),
            security ? AppMisconductCategory.Security : AppMisconductCategory.Complaint,
            description,
            cancellationToken));

    public Task<string?> DecideReportAsync(
        OperatorContext @operator, Guid reportId, OperatorReportDecision decision, string note, CancellationToken cancellationToken) =>
        ActAsync<DecideAppReportHandler>(h => h.HandleAsync(
            @operator,
            new AppMisconductReportId(reportId),
            decision switch
            {
                OperatorReportDecision.Dismiss => AppMisconductDecision.Dismissed,
                OperatorReportDecision.Clear => AppMisconductDecision.Cleared,
                _ => AppMisconductDecision.Revoked,
            },
            note,
            cancellationToken));

    public async Task<IReadOnlyList<OperatorDeveloperRow>> ListDevelopersAsync(CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var rows = await scope.ServiceProvider.GetRequiredService<ListDevelopersForOperatorHandler>()
            .HandleAsync(cancellationToken).ConfigureAwait(false);
        return [.. rows.Select(ToRow)];
    }

    public Task<string?> VerifyDeveloperAsync(OperatorContext @operator, Guid developerId, string reason, CancellationToken cancellationToken) =>
        ActAsync<VerifyDeveloperHandler>(h => h.HandleAsync(@operator, new DeveloperAccountId(developerId), reason, cancellationToken));

    public Task<string?> SuspendDeveloperAsync(
        OperatorContext @operator, Guid developerId, OperatorSuspensionKind kind, string reason, CancellationToken cancellationToken) =>
        ActAsync<SuspendDeveloperHandler>(h => h.HandleAsync(
            @operator,
            new DeveloperAccountId(developerId),
            kind == OperatorSuspensionKind.Security ? DeveloperSuspensionKind.Security : DeveloperSuspensionKind.Complaint,
            reason,
            cancellationToken));

    public Task<string?> ReinstateDeveloperAsync(OperatorContext @operator, Guid developerId, string reason, CancellationToken cancellationToken) =>
        ActAsync<ReinstateDeveloperHandler>(h => h.HandleAsync(@operator, new DeveloperAccountId(developerId), reason, cancellationToken));

    // Only a domain refusal is an answer; anything else is a fault and goes up.
    private async Task<string?> ActAsync<THandler>(Func<THandler, Task> act)
        where THandler : notnull
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        try
        {
            await act(scope.ServiceProvider.GetRequiredService<THandler>()).ConfigureAwait(false);
            return null;
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return ex.Message;
        }
    }

    private static OperatorDeveloperRow ToRow(DeveloperForOperator d) => new(
        d.Id.Value,
        d.DisplayName,
        d.RegisteredAt,
        d.IsVerified,
        d.SuspendedAt is { } at
            ? new OperatorDeveloperSuspension(KindOf(d.SuspensionKind), d.SuspensionReason, at)
            : null,
        [.. d.Apps.Select(a => new OperatorDeveloperApp(a.Id.Value, a.Name, a.Visibility == AppVisibility.Public))]);

    private static OperatorVersionRow ToRow(VersionForOperator v) => new(
        v.AppId.Value,
        v.AppName,
        v.Visibility == AppVisibility.Public,
        v.Number,
        v.SubmittedAt,
        [.. v.Scopes.Select(s => s.ToString())],
        [.. v.NewScopes.Select(s => s.ToString())],
        v.WebhookUrl,
        v.RedirectUri,
        v.DeveloperName,
        v.DeveloperVerifiedAt,
        v.DeveloperSuspendedAt is { } at ? new OperatorDeveloperSuspension(KindOf(v.DeveloperSuspensionKind), null, at) : null);

    private static OperatorSuspensionKind? KindOf(DeveloperSuspensionKind? kind) => kind switch
    {
        DeveloperSuspensionKind.Security => OperatorSuspensionKind.Security,
        DeveloperSuspensionKind.Complaint => OperatorSuspensionKind.Complaint,
        _ => null,
    };
}
