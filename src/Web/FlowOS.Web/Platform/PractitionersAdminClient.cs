// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Practitioner.Application.PlatformAdmin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Platform;

public sealed record PractitionersResult<T>(T? Value, string? Error)
{
    public bool Ok => Error is null;

    public static PractitionersResult<T> Success(T value) => new(value, null);

    public static PractitionersResult<T> Fail(string error) => new(default, error);
}

/// <summary>
/// The platform operator's practitioner directory (#5980). Read-only: DEC-139 §5 keeps operator hiding out of
/// <c>PractitionerProfile.Suspend()</c>, so no action lives here.
/// </summary>
public interface IPractitionersAdminClient
{
    Task<PractitionersResult<PractitionerPage>> ListAsync(string? term, int skip, string operatorId, CancellationToken cancellationToken);
}

// Each call resolves its handler from its OWN fresh DI child scope (#2453, ADR-0014).
public sealed class PractitionersAdminClient : IPractitionersAdminClient
{
    public const string ErrorAuditFailed = "practitioners.audit_failed";
    public const string ErrorReadFailed = "practitioners.read_failed";
    public const string ErrorNoOperator = "practitioners.no_operator";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<PractitionersAdminClient> _logger;

    public PractitionersAdminClient(IServiceScopeFactory scopeFactory, ILogger<PractitionersAdminClient> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task<PractitionersResult<PractitionerPage>> ListAsync(
        string? term, int skip, string operatorId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(operatorId, out var actor))
            return PractitionersResult<PractitionerPage>.Fail(ErrorNoOperator);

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

            return PractitionersResult<PractitionerPage>.Success(page);
        }
        catch (OperatorAuditFailedException ex)
        {
            _logger.LogError(ex, "The operator audit entry for a platform practitioner search could not be written");
            return PractitionersResult<PractitionerPage>.Fail(ErrorAuditFailed);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "A platform practitioner read failed");
            return PractitionersResult<PractitionerPage>.Fail(ErrorReadFailed);
        }
    }
}
