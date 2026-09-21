// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Payments.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Platform;

public sealed record StudiosResult<T>(T? Value, string? Error)
{
    public bool Ok => Error is null;

    public static StudiosResult<T> Success(T value) => new(value, null);

    public static StudiosResult<T> Fail(string error) => new(default, error);
}

/// <summary>
/// The platform operator's studio directory (#5978). Read-only, and separate from any studio-facing client:
/// every read here spans tenants, so the only callers are surfaces behind <c>AuthorizationPolicies.PlatformAdmin</c>.
/// </summary>
public interface IStudiosAdminClient
{
    Task<StudiosResult<StudioPage>> ListAsync(string? term, int skip, string operatorId, CancellationToken cancellationToken);

    /// <returns>Success with a null value when no such studio exists — and no audit entry, nothing was opened.</returns>
    Task<StudiosResult<StudioDetail?>> GetAsync(Guid studioId, string operatorId, CancellationToken cancellationToken);

    /// <summary>
    /// The «Оплата клієнтів» section (Payments). Its own call and its own failure, so one failing section does not
    /// blank the page; the page calls it only after <see cref="GetAsync"/> opened (and audited) the studio.
    /// </summary>
    Task<StudiosResult<IReadOnlyList<StudioPaymentConnection>>> GetPaymentConnectionsAsync(
        Guid studioId, string operatorId, CancellationToken cancellationToken);
}

// Each call resolves its handler from its OWN fresh DI child scope (#2453, ADR-0014): the circuit-scoped
// DbContext is shared by every component on screen, and two overlapping reads on it crash.
public sealed class StudiosAdminClient : IStudiosAdminClient
{
    public const string ErrorAuditFailed = "studios.audit_failed";
    public const string ErrorReadFailed = "studios.read_failed";
    public const string ErrorNoOperator = "studios.no_operator";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<StudiosAdminClient> _logger;

    public StudiosAdminClient(IServiceScopeFactory scopeFactory, ILogger<StudiosAdminClient> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public Task<StudiosResult<StudioPage>> ListAsync(
        string? term, int skip, string operatorId, CancellationToken cancellationToken)
        => RunAsync(
            operatorId,
            (sp, op, ct) => sp.GetRequiredService<ListStudiosForOperatorHandler>()
                .HandleAsync(new ListStudiosForOperatorQuery(op, term, skip), ct),
            cancellationToken);

    public Task<StudiosResult<StudioDetail?>> GetAsync(Guid studioId, string operatorId, CancellationToken cancellationToken)
        => RunAsync(
            operatorId,
            (sp, op, ct) => sp.GetRequiredService<GetStudioForOperatorHandler>()
                .HandleAsync(new GetStudioForOperatorQuery(op, studioId), ct),
            cancellationToken);

    public Task<StudiosResult<IReadOnlyList<StudioPaymentConnection>>> GetPaymentConnectionsAsync(
        Guid studioId, string operatorId, CancellationToken cancellationToken)
        => RunAsync(
            operatorId,
            (sp, op, ct) => sp.GetRequiredService<GetStudioPaymentConnectionsForOperatorHandler>()
                .HandleAsync(new GetStudioPaymentConnectionsForOperatorQuery(op, studioId), ct),
            cancellationToken);

    // The handlers wrap ONLY the audit write in OperatorAuditFailedException, so the two failures stay apart:
    // an audit failure is the fail-closed rule (no data shown, and the operator is told the entry was not
    // written); anything else is an ordinary read failure.
    private async Task<StudiosResult<T>> RunAsync<T>(
        string operatorId,
        Func<IServiceProvider, OperatorContext, CancellationToken, Task<T>> work,
        CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(operatorId, out var actor))
            return StudiosResult<T>.Fail(ErrorNoOperator);

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var context = new OperatorContext(PlatformActorId.From(actor), System.Diagnostics.Activity.Current?.TraceId.ToString());
            return StudiosResult<T>.Success(await work(scope.ServiceProvider, context, cancellationToken).ConfigureAwait(false));
        }
        catch (OperatorAuditFailedException ex)
        {
            _logger.LogError(ex, "The operator audit entry for a platform studio read could not be written");
            return StudiosResult<T>.Fail(ErrorAuditFailed);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "A platform studio read failed");
            return StudiosResult<T>.Fail(ErrorReadFailed);
        }
    }
}
