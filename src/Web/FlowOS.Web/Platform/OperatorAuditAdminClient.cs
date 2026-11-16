// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Audit;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Platform;

/// <summary>Who an audit row says acted. Sentinels are kinds, not ids, so the page can render words for them.</summary>
public enum AuditActorKind
{
    /// <summary>A real operator account; <see cref="AuditActorView.Display"/> is its email or masked phone, when it still resolves.</summary>
    Operator,

    /// <summary>The retention sweep (<see cref="OperatorAuditEntry.SystemActor"/>).</summary>
    System,

    /// <summary>An actor recorded only as a string — a migrated row, or a studio Host / provisioning write.</summary>
    Recorded,
}

public sealed record AuditActorView(AuditActorKind Kind, Guid Id, string? Display);

public sealed record AuditEntryView(
    Guid Id,
    string Action,
    DateTimeOffset OccurredAtUtc,
    AuditActorView Actor,
    OperatorAuditSubjectKind? SubjectKind,
    Guid? SubjectId,
    Guid? StudioId,
    string? StudioName,
    string? Reason,
    string? SearchTerm,
    IReadOnlyList<OperatorAuditFieldChange>? Changes = null);

/// <param name="AsOfUtc">The snapshot this page was read against; hand it back for the NEXT page of the same list,
/// or the offset drifts (each load writes a view entry at the top of a newest-first log).</param>
public sealed record AuditPageView(IReadOnlyList<AuditEntryView> Items, bool HasMore, int Skip, DateTimeOffset AsOfUtc);

public sealed record AuditLogResult<T>(T? Value, string? Error)
{
    public bool Ok => Error is null;

    public static AuditLogResult<T> Success(T value) => new(value, null);

    public static AuditLogResult<T> Fail(string error) => new(default, error);
}

/// <summary>
/// The operator audit trail, read (#5973). A platform-admin-only client, separate from any person-facing one
/// (the <c>IPrivacyRequestAdminClient</c> precedent): every row names an operator's interest in other people.
/// </summary>
public interface IOperatorAuditAdminClient
{
    Task<AuditLogResult<AuditPageView>> ListAsync(
        OperatorContext operatorContext, OperatorAuditFilter filter, int skip, DateTimeOffset? asOfUtc, CancellationToken cancellationToken);
}

// The audit write, the operator reader and the tenant reader sit on different DbContexts, and one
// circuit-scoped context shared by overlapping calls is the crash ADR-0014 exists for: every step resolves what
// it needs from its OWN fresh child scope.
public sealed class OperatorAuditAdminClient : IOperatorAuditAdminClient
{
    /// <summary>The handler refused to record the view, so it returned nothing — fail closed (ADR-0022 §1).</summary>
    public const string ErrorAuditFailed = "audit.view_not_recorded";

    public const string ErrorReadFailed = "audit.read_failed";

    public const int PageSize = ListOperatorAuditEntriesQuery.DefaultPageSize;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<OperatorAuditAdminClient> _logger;

    public OperatorAuditAdminClient(IServiceScopeFactory scopeFactory, ILogger<OperatorAuditAdminClient> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task<AuditLogResult<AuditPageView>> ListAsync(
        OperatorContext operatorContext, OperatorAuditFilter filter, int skip, DateTimeOffset? asOfUtc, CancellationToken cancellationToken)
    {
        OperatorAuditPage page;
        try
        {
            page = await WithScope(
                (sp, ct) => sp.GetRequiredService<ListOperatorAuditEntriesHandler>()
                    .HandleAsync(new ListOperatorAuditEntriesQuery(operatorContext, filter, skip, PageSize, asOfUtc), ct),
                cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // One arm classifies, rather than an arm per code: a refused audit write is the only failure the
            // page words differently, and every other one — a domain code included — is a failed read. The
            // exception is logged HERE: the page only ever sees the code, and a failure of the audit page
            // that cannot be diagnosed from the log is the one place that hurts most.
            _logger.LogWarning(ex, "Reading the operator audit log failed");
            return AuditLogResult<AuditPageView>.Fail(
                ex is InvalidOperationException { Message: ListOperatorAuditEntriesHandler.ViewNotRecorded }
                    ? ErrorAuditFailed
                    : ErrorReadFailed);
        }

        // Names are a decoration, never a dependency: the rows above are the evidence, and a failed look-up
        // degrades to the id rather than failing a page that has already been audited.
        var operators = await TryResolveOperatorsAsync(page.Items, cancellationToken);
        var studios = await TryResolveStudiosAsync(page.Items, cancellationToken);

        var items = page.Items.Select(e => new AuditEntryView(
            e.Id,
            e.Action,
            e.OccurredAtUtc,
            ToActor(e, operators),
            e.SubjectKind,
            e.SubjectId,
            e.SubjectStudioId,
            e.SubjectStudioId is { } studio && studios.TryGetValue(studio, out var name) ? name : null,
            e.Reason,
            e.SearchTerm,
            e.Changes)).ToList();

        return AuditLogResult<AuditPageView>.Success(new AuditPageView(items, page.HasMore, skip, page.AsOfUtc));
    }

    private static AuditActorView ToActor(OperatorAuditEntryDto entry, IReadOnlyDictionary<Guid, string> operators)
    {
        if (entry.ActorId == OperatorAuditEntry.SystemActor.Value)
            return new AuditActorView(AuditActorKind.System, entry.ActorId, null);

        if (entry.ActorId == OperatorAuditEntry.LegacyOperator.Value)
            return new AuditActorView(AuditActorKind.Recorded, entry.ActorId, entry.LegacyActor);

        return new AuditActorView(
            AuditActorKind.Operator, entry.ActorId, operators.TryGetValue(entry.ActorId, out var display) ? display : null);
    }

    private async Task<IReadOnlyDictionary<Guid, string>> TryResolveOperatorsAsync(
        IReadOnlyList<OperatorAuditEntryDto> items, CancellationToken cancellationToken)
    {
        var ids = items.Select(e => e.ActorId)
            .Where(id => id != OperatorAuditEntry.SystemActor.Value && id != OperatorAuditEntry.LegacyOperator.Value)
            .Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<Guid, string>();

        try
        {
            var accounts = await WithScope(
                (sp, ct) => sp.GetRequiredService<IPersonAccountReader>().FindByIdsAsync(ids, ct), cancellationToken);
            return accounts
                .Select(a => (a.AccountId, Display: a.Email ?? a.PhoneMasked))
                .Where(a => a.Display is not null)
                .ToDictionary(a => a.AccountId, a => a.Display!);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Operator names could not be resolved for the audit log; rows fall back to ids");
            return new Dictionary<Guid, string>();
        }
    }

    private async Task<IReadOnlyDictionary<Guid, string>> TryResolveStudiosAsync(
        IReadOnlyList<OperatorAuditEntryDto> items, CancellationToken cancellationToken)
    {
        var ids = items.Select(e => e.SubjectStudioId).OfType<Guid>().Distinct().ToList();
        if (ids.Count == 0)
            return new Dictionary<Guid, string>();

        try
        {
            return await WithScope(async (sp, ct) =>
            {
                var tenants = sp.GetRequiredService<ITenantRepository>();
                var names = new Dictionary<Guid, string>();
                foreach (var id in ids)
                {
                    if (await tenants.FindAsync(new TenantId(id), ct).ConfigureAwait(false) is { } tenant)
                        names[id] = tenant.Name;
                }

                return (IReadOnlyDictionary<Guid, string>)names;
            }, cancellationToken);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Studio names could not be resolved for the audit log; rows fall back to ids");
            return new Dictionary<Guid, string>();
        }
    }

    private async Task<T> WithScope<T>(Func<IServiceProvider, CancellationToken, Task<T>> work, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await work(scope.ServiceProvider, cancellationToken).ConfigureAwait(false);
    }
}
