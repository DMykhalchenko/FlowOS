// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.Hiding;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Practitioner.Application.PlatformAdmin;
using FlowOS.BuildingBlocks.Application.Errors;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Platform;

// Each call resolves its handler from its OWN fresh DI child scope (#2453, ADR-0014).
public sealed class PractitionersAdminClient : IPractitionersAdminClient
{
    public const string ErrorAuditFailed = "practitioners.audit_failed";
    public const string ErrorReadFailed = "practitioners.read_failed";
    public const string ErrorNoOperator = "practitioners.no_operator";
    public const string ErrorChangeFailed = "practitioners.change_failed";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PractitionersAdminClient> _logger;

    public PractitionersAdminClient(IServiceScopeFactory scopeFactory, ILogger<PractitionersAdminClient> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task<PractitionersResult<OperatorPractitionerList>> ListAsync(
        string? term, int skip, string operatorId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(operatorId, out var actor))
            return PractitionersResult<OperatorPractitionerList>.Fail(ErrorNoOperator);

        var searched = string.IsNullOrWhiteSpace(term) ? null : term.Trim();

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var context = new OperatorContext(PlatformActorId.From(actor), System.Diagnostics.Activity.Current?.TraceId.ToString());
            var page = await scope.ServiceProvider.GetRequiredService<ListPractitionersForOperatorHandler>()
                .HandleAsync(new ListPractitionersForOperatorQuery(context, searched, skip), cancellationToken).ConfigureAwait(false);

            // The read ran first, so a failed read leaves no entry claiming it was shown; the entry is written
            // BEFORE the rows are returned, so a failed write returns none (ADR-0022 §1, §2). A list with no
            // term carries only a public name and address and is not audited.
            if (searched is not null)
            {
                try
                {
                    await scope.ServiceProvider.GetRequiredService<OperatorAuditTrail>()
                        .RecordSearchAsync(context, OperatorAuditActions.PractitionersSearch, searched, cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    throw new OperatorAuditFailedException(ex);
                }
            }

            // Read after the audit gate, so a search that was refused shows no rows AND no hidden state. A failed
            // read here is a failed read of the page: «not hidden» is never the answer to «could not tell».
            var hidden = await scope.ServiceProvider.GetRequiredService<ISubjectHidingStore>()
                .CatalogueHiddenAmongAsync([.. page.Items.Select(i => i.ActorId)], cancellationToken).ConfigureAwait(false);

            return PractitionersResult<OperatorPractitionerList>.Success(new OperatorPractitionerList(page, hidden));
        }
        catch (OperatorAuditFailedException ex)
        {
            _logger.LogError(ex, "The operator audit entry for a platform practitioner search could not be written");
            return PractitionersResult<OperatorPractitionerList>.Fail(ErrorAuditFailed);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "A platform practitioner read failed");
            return PractitionersResult<OperatorPractitionerList>.Fail(ErrorReadFailed);
        }
    }
    public Task<PractitionersResult<bool>> HideFromCatalogueAsync(
        Guid actorId, string reason, string displayReason, string operatorId, CancellationToken cancellationToken) =>
        ChangeAsync(operatorId, (handler, context) => handler.HideAsync(new HideFromCatalogueCommand(context, actorId, reason, displayReason), cancellationToken));

    public Task<PractitionersResult<bool>> RestoreToCatalogueAsync(
        Guid actorId, string reason, string operatorId, CancellationToken cancellationToken) =>
        ChangeAsync(operatorId, (handler, context) => handler.ClearAsync(new ClearCatalogueHideCommand(context, actorId, reason), cancellationToken));

    public async Task<PractitionersResult<bool>> TakeDownOwnDisciplineAsync(
        Guid profileId, string disciplineName, string reason, string operatorId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(operatorId, out var actor))
            return PractitionersResult<bool>.Fail(ErrorNoOperator);

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Practitioner.Application.Commands.TakeDownOwnDisciplineHandler>()
                .HandleAsync(new FlowOS.Modules.Practitioner.Application.Commands.TakeDownOwnDisciplineCommand(
                    FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId.From(profileId), disciplineName, reason, PlatformActorId.From(actor)), cancellationToken)
                .ConfigureAwait(false);
            return PractitionersResult<bool>.Success(true);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return PractitionersResult<bool>.Fail(ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "A platform own-discipline take-down failed");
            return PractitionersResult<bool>.Fail(ErrorChangeFailed);
        }
    }

    public async Task<PractitionersResult<Guid>> WriteAsync(Guid actorId, string text, string reason, string operatorId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(operatorId, out var actor))
            return PractitionersResult<Guid>.Fail(ErrorNoOperator);

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var context = new OperatorContext(PlatformActorId.From(actor), System.Diagnostics.Activity.Current?.TraceId.ToString());
            var conversation = await scope.ServiceProvider.GetRequiredService<WriteToPractitionerHandler>()
                .HandleAsync(new WriteToPractitionerCommand(context, actorId, text, reason), cancellationToken).ConfigureAwait(false);
            return PractitionersResult<Guid>.Success(conversation);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return PractitionersResult<Guid>.Fail(ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Writing to a practitioner failed");
            return PractitionersResult<Guid>.Fail(ErrorChangeFailed);
        }
    }

    // Null when the operator's profile has no first name, or it cannot be read: the sheet then says «Підтримка FlowOS» alone.
    public async Task<string?> GetOperatorFirstNameAsync(string operatorId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(operatorId, out var actor))
            return null;

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            return await scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Conversations.Application.ISupportOperatorNameReader>()
                .ReadFirstNameAsync(PlatformActorId.From(actor), cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "Reading the operator's first name failed");
            return null;
        }
    }

    // A refusal the domain or handler names (a dot-namespaced key) reaches the page as that key, so it can say
    // WHICH refusal it was; anything else is the generic failure and is logged, never shown as done.
    private async Task<PractitionersResult<bool>> ChangeAsync(
        string operatorId, Func<CatalogueHideHandler, OperatorContext, Task> act)
    {
        if (!Guid.TryParse(operatorId, out var actor))
            return PractitionersResult<bool>.Fail(ErrorNoOperator);

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var context = new OperatorContext(PlatformActorId.From(actor), System.Diagnostics.Activity.Current?.TraceId.ToString());
            await act(scope.ServiceProvider.GetRequiredService<CatalogueHideHandler>(), context).ConfigureAwait(false);
            return PractitionersResult<bool>.Success(true);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return PractitionersResult<bool>.Fail(ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "A platform catalogue hide change failed");
            return PractitionersResult<bool>.Fail(ErrorChangeFailed);
        }
    }
}
