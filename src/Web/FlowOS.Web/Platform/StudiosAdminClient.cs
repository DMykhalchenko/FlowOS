// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.PlatformAdmin;
using FlowOS.Modules.Booking.Application.PlatformAdmin;
using FlowOS.Modules.Leasing.Application.PlatformAdmin;
using FlowOS.Modules.CRM.Application.PlatformAdmin;
using FlowOS.Modules.Integrations.Application.PlatformAdmin;
using FlowOS.Modules.Payments.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Scheduling.Application.PlatformAdmin;
using FlowOS.Modules.Telegram.Application.PlatformAdmin;
using FlowOS.Web.Overview;
using FlowOS.Web.Scheduling;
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
/// The platform operator's studio directory (#5978) and its three status actions (#5979). Separate from any
/// studio-facing client: every call here spans tenants, so the only callers are surfaces behind
/// <c>AuthorizationPolicies.PlatformAdmin</c>.
/// </summary>
public interface IStudiosAdminClient
{
    Task<StudiosResult<StudioPage>> ListAsync(
        string? term, int skip, string operatorId, CancellationToken cancellationToken, StudioListFilter filter = StudioListFilter.All);

    /// <returns>Success with a null value when no such studio exists — and no audit entry, nothing was opened.</returns>
    Task<StudiosResult<StudioDetail?>> GetAsync(Guid studioId, string operatorId, CancellationToken cancellationToken);

    /// <summary>
    /// Suspend, reactivate or deactivate one studio. The operator is the signed-in one, and the change and its audit
    /// entry are one transaction. Domain refusals (<c>tenant.reason_required</c>, <c>tenant.already_deactivated</c>,
    /// <c>tenant.not_found</c>) come back as the error, verbatim.
    /// </summary>
    Task<StudiosResult<TenantStatusChangeResult>> ChangeStatusAsync(
        Guid studioId, StudioStatusAction action, string? reason, string operatorId, CancellationToken cancellationToken);

    /// <summary>
    /// The studio's status as it is now, and nothing else. Not audited, because it discloses no personal data — it
    /// is how the page learns what became of a write whose outcome it could not read.
    /// </summary>
    Task<StudiosResult<TenantStatus?>> GetStatusAsync(Guid studioId, CancellationToken cancellationToken);

    /// <summary>
    /// The closed value a suspension shows its owner (DEC-296, #7540) — never the operator's free text. Not audited: a
    /// closed set discloses nothing, and the page asks only for a studio whose opening was audited.
    /// </summary>
    Task<StudiosResult<SuspensionDisplayReason>> GetSuspensionReasonAsync(Guid studioId, CancellationToken cancellationToken);

    /// <summary>
    /// The «Оплата клієнтів» section (Payments). Its own call and its own failure, so one failing section does not
    /// blank the page; the page calls it only after <see cref="GetAsync"/> opened (and audited) the studio.
    /// </summary>
    Task<StudiosResult<IReadOnlyList<StudioPaymentConnection>>> GetPaymentConnectionsAsync(
        Guid studioId, string operatorId, CancellationToken cancellationToken);

    /// <summary>
    /// The «Інтеграції» section (Integrations). Same contract as <see cref="GetPaymentConnectionsAsync"/>: its own
    /// call, its own failure, and called only after the studio's opening was audited.
    /// </summary>
    Task<StudiosResult<IReadOnlyList<StudioIntegration>>> GetIntegrationsAsync(
        Guid studioId, string operatorId, CancellationToken cancellationToken);

    /// <summary>
    /// The «Telegram-бот» section (Telegram). Same contract as <see cref="GetPaymentConnectionsAsync"/>; a success
    /// with a null value means the studio has no bot — a fact, where a failure is not.
    /// </summary>
    Task<StudiosResult<StudioTelegramBot?>> GetTelegramBotAsync(
        Guid studioId, string operatorId, CancellationToken cancellationToken);

    /// <summary>
    /// «Учні N» on the studio card (D34-S2): a number, never a person. Same contract as <see cref="GetPaymentConnectionsAsync"/> — its own
    /// call, its own failure, called only after the studio's opening was audited.
    /// </summary>
    Task<StudiosResult<int>> GetStudentCountAsync(Guid studioId, string operatorId, CancellationToken cancellationToken);

    /// <summary>
    /// «Цього тижня N записів» on the studio card (D34-S2, D33-T2): the not-cancelled bookings of the classes that start in the current
    /// Monday-first week in the studio zone (<see cref="StudioTime"/>, one for the platform). A number, never a person. Same contract as <see cref="GetStudentCountAsync"/>.
    /// </summary>
    Task<StudiosResult<int>> GetWeekBookingsAsync(Guid studioId, string operatorId, CancellationToken cancellationToken);

    /// <summary>
    /// «Активність» of the list (D34-S1): when each of these spaces last had a booking requested or held and closed a class — the later of the two,
    /// a moment and never a person. A space with neither is absent from the result. Booking and Attendance are asked separately (neither reads the other)
    /// and one failing is a failure of the whole read: a half answer would show a space as quieter than it is.
    /// </summary>
    Task<StudiosResult<IReadOnlyDictionary<Guid, DateTimeOffset>>> GetActivityAsync(
        IReadOnlyCollection<Guid> studioIds, string operatorId, CancellationToken cancellationToken);

    /// <summary>
    /// «Ліміти» of the studio card (D34-S2, owner answer 2026-11-26): the plan's limit AND the space's use, side by side — the rentable halls (Leasing) and
    /// the online classes of the studio's current week (Scheduling), each with the limit Platform states for the space (null with Pro). Numbers only. Same contract
    /// as <see cref="GetStudentCountAsync"/> — its own call, its own failure, called only after the studio's opening was audited.
    /// </summary>
    Task<StudiosResult<StudioLimits>> GetLimitsAsync(Guid studioId, string operatorId, CancellationToken cancellationToken);

    /// <summary>
    /// «Власник» of the studio card (D34-S2): the name of the owner the card shows first, null when that person has no profile. Its own call and its own failure, called only after the studio's
    /// opening was audited; the account must be one of the studio's owners.
    /// </summary>
    Task<StudiosResult<string?>> GetOwnerNameAsync(Guid studioId, Guid ownerAccountId, string operatorId, CancellationToken cancellationToken);

    /// <summary>
    /// «Написати власнику» (D34-K7, D52-X40, DEC-425): the operator writes to the studio's owners and administrators in the space's thread «Підтримка FlowOS». The reason is
    /// required and goes to the Audit only; a refusal comes back as its domain code (a reason too short, an empty text). Returns the conversation's id.
    /// </summary>
    Task<StudiosResult<Guid>> WriteToOwnerAsync(Guid studioId, string? text, string? reason, string operatorId, CancellationToken cancellationToken);

    /// <summary>The operator's own first name as the space will read it («Данило · Підтримка FlowOS»), or null when their profile has none. Not audited: it is the operator's own.</summary>
    Task<StudiosResult<string?>> GetOperatorFirstNameAsync(string operatorId, CancellationToken cancellationToken);
}

/// <summary>A null limit is «no limit» (a space with Pro); the use is always a number, because «без ліміту» still shows what the space uses.</summary>
public sealed record StudioLimits(int? HallsLimit, int HallsUsed, int? OnlineLimit, int OnlineUsed)
{
    public bool HasNoLimit => HallsLimit is null && OnlineLimit is null;
}

// Each call resolves its handler from its OWN fresh DI child scope (#2453, ADR-0014): the circuit-scoped
// DbContext is shared by every component on screen, and two overlapping reads on it crash.
public sealed class StudiosAdminClient : IStudiosAdminClient
{
    public const string ErrorAuditFailed = "studios.audit_failed";
    public const string ErrorReadFailed = "studios.read_failed";
    public const string ErrorNoOperator = "studios.no_operator";
    public const string ErrorWriteFailed = "studios.write_failed";

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<StudiosAdminClient> _logger;
    private readonly TimeProvider _clock;
    private readonly StudioTime _studioTime;

    public StudiosAdminClient(IServiceScopeFactory scopeFactory, ILogger<StudiosAdminClient> logger, TimeProvider clock, StudioTime studioTime)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
        _clock = clock;
        _studioTime = studioTime;
    }

    public Task<StudiosResult<StudioPage>> ListAsync(
        string? term, int skip, string operatorId, CancellationToken cancellationToken, StudioListFilter filter = StudioListFilter.All)
        => RunAsync(
            operatorId,
            (sp, op, ct) => sp.GetRequiredService<ListStudiosForOperatorHandler>()
                .HandleAsync(new ListStudiosForOperatorQuery(op, term, skip, Filter: filter), ct),
            cancellationToken);

    public Task<StudiosResult<StudioDetail?>> GetAsync(Guid studioId, string operatorId, CancellationToken cancellationToken)
        => RunAsync(
            operatorId,
            (sp, op, ct) => sp.GetRequiredService<GetStudioForOperatorHandler>()
                .HandleAsync(new GetStudioForOperatorQuery(op, studioId), ct),
            cancellationToken);

    public async Task<StudiosResult<TenantStatusChangeResult>> ChangeStatusAsync(
        Guid studioId, StudioStatusAction action, string? reason, string operatorId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(operatorId, out var actor))
            return StudiosResult<TenantStatusChangeResult>.Fail(ErrorNoOperator);

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var sp = scope.ServiceProvider;
            var context = new OperatorContext(PlatformActorId.From(actor), System.Diagnostics.Activity.Current?.TraceId.ToString());
            var id = new TenantId(studioId);

            var result = action switch
            {
                StudioStatusAction.Suspend => await sp.GetRequiredService<SuspendTenantHandler>()
                    .HandleAsync(new SuspendTenantCommand(id, context, reason ?? string.Empty), cancellationToken).ConfigureAwait(false),
                StudioStatusAction.Deactivate => await sp.GetRequiredService<DeactivateTenantHandler>()
                    .HandleAsync(new DeactivateTenantCommand(id, context, reason ?? string.Empty), cancellationToken).ConfigureAwait(false),
                _ => await sp.GetRequiredService<ActivateTenantHandler>()
                    .HandleAsync(new ActivateTenantCommand(id, context, reason ?? string.Empty), cancellationToken).ConfigureAwait(false),
            };
            return StudiosResult<TenantStatusChangeResult>.Success(result);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            // A domain refusal is an answer, not a failure: the key reaches the page as a code it localizes.
            return StudiosResult<TenantStatusChangeResult>.Fail(ex.Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "A platform studio status change failed");
            return StudiosResult<TenantStatusChangeResult>.Fail(ErrorWriteFailed);
        }
    }

    public async Task<StudiosResult<TenantStatus?>> GetStatusAsync(Guid studioId, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var status = await scope.ServiceProvider.GetRequiredService<ITenantStatusQuery>()
                .GetStatusAsync(new TenantId(studioId), cancellationToken).ConfigureAwait(false);
            return StudiosResult<TenantStatus?>.Success(status);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "A platform studio status read failed");
            return StudiosResult<TenantStatus?>.Fail(ErrorReadFailed);
        }
    }

    public async Task<StudiosResult<SuspensionDisplayReason>> GetSuspensionReasonAsync(Guid studioId, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var reason = await scope.ServiceProvider.GetRequiredService<ITenantSuspensionReasonQuery>()
                .GetDisplayReasonAsync(new TenantId(studioId), cancellationToken).ConfigureAwait(false);
            return StudiosResult<SuspensionDisplayReason>.Success(reason);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "A platform studio suspension reason read failed");
            return StudiosResult<SuspensionDisplayReason>.Fail(ErrorReadFailed);
        }
    }

    public Task<StudiosResult<IReadOnlyList<StudioPaymentConnection>>> GetPaymentConnectionsAsync(
        Guid studioId, string operatorId, CancellationToken cancellationToken)
        => RunAsync(
            operatorId,
            (sp, op, ct) => sp.GetRequiredService<GetStudioPaymentConnectionsForOperatorHandler>()
                .HandleAsync(new GetStudioPaymentConnectionsForOperatorQuery(op, studioId), ct),
            cancellationToken);

    public Task<StudiosResult<IReadOnlyList<StudioIntegration>>> GetIntegrationsAsync(
        Guid studioId, string operatorId, CancellationToken cancellationToken)
        => RunAsync(
            operatorId,
            (sp, op, ct) => sp.GetRequiredService<ListStudioIntegrationsForOperatorHandler>()
                .HandleAsync(new ListStudioIntegrationsForOperatorQuery(op, studioId), ct),
            cancellationToken);

    public Task<StudiosResult<StudioTelegramBot?>> GetTelegramBotAsync(
        Guid studioId, string operatorId, CancellationToken cancellationToken)
        => RunAsync(
            operatorId,
            (sp, op, ct) => sp.GetRequiredService<GetStudioTelegramBotForOperatorHandler>()
                .HandleAsync(new GetStudioTelegramBotForOperatorQuery(op, studioId), ct),
            cancellationToken);

    public Task<StudiosResult<int>> GetStudentCountAsync(Guid studioId, string operatorId, CancellationToken cancellationToken)
        => RunAsync(
            operatorId,
            async (sp, op, ct) => (await sp.GetRequiredService<GetStudioStudentCountForOperatorHandler>()
                .HandleAsync(new GetStudioStudentCountForOperatorQuery(op, studioId), ct).ConfigureAwait(false)).Students,
            cancellationToken);

    // The window is inclusive at both ends in Scheduling, and ToUtc is next Monday's midnight: a class starting then is next week's.
    // Scheduling names the classes of the week and Booking counts their bookings: Booking cannot see class time, and neither module reads the other.
    public Task<StudiosResult<int>> GetWeekBookingsAsync(Guid studioId, string operatorId, CancellationToken cancellationToken)
        => RunAsync(
            operatorId,
            async (sp, op, ct) =>
            {
                var week = SpaceOverviewCalculator.Windows(OverviewPeriod.Week, _clock.GetUtcNow(), _studioTime.Zone).Current;
                var slotIds = await sp.GetRequiredService<GetStudioClassIdsInWindowForOperatorHandler>()
                    .HandleAsync(new GetStudioClassIdsInWindowForOperatorQuery(op, studioId, week.FromUtc, week.ToUtc.AddTicks(-1)), ct).ConfigureAwait(false);
                return (await sp.GetRequiredService<GetStudioBookingsOfClassesForOperatorHandler>()
                    .HandleAsync(new GetStudioBookingsOfClassesForOperatorQuery(op, slotIds), ct).ConfigureAwait(false)).Bookings;
            },
            cancellationToken);

    public Task<StudiosResult<IReadOnlyDictionary<Guid, DateTimeOffset>>> GetActivityAsync(
        IReadOnlyCollection<Guid> studioIds, string operatorId, CancellationToken cancellationToken)
        => RunAsync<IReadOnlyDictionary<Guid, DateTimeOffset>>(
            operatorId,
            async (sp, op, ct) =>
            {
                var booked = await sp.GetRequiredService<GetStudiosLastBookingForOperatorHandler>()
                    .HandleAsync(new GetStudiosLastBookingForOperatorQuery(op, studioIds), ct).ConfigureAwait(false);
                var held = await sp.GetRequiredService<GetStudiosLastHeldClassForOperatorHandler>()
                    .HandleAsync(new GetStudiosLastHeldClassForOperatorQuery(op, studioIds), ct).ConfigureAwait(false);

                var latest = new Dictionary<Guid, DateTimeOffset>(booked.LastRequestedAt);
                foreach (var (studio, at) in held.LastSealedAt)
                    latest[studio] = latest.TryGetValue(studio, out var other) && other > at ? other : at;
                return latest;
            },
            cancellationToken);

    public async Task<StudiosResult<Guid>> WriteToOwnerAsync(Guid studioId, string? text, string? reason, string operatorId, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(operatorId, out var actor))
            return StudiosResult<Guid>.Fail(ErrorNoOperator);

        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var context = new OperatorContext(PlatformActorId.From(actor), System.Diagnostics.Activity.Current?.TraceId.ToString());
            var conversation = await scope.ServiceProvider.GetRequiredService<WriteToStudioOwnersHandler>()
                .HandleAsync(new WriteToStudioOwnersCommand(context, studioId, text, reason), cancellationToken).ConfigureAwait(false);
            return StudiosResult<Guid>.Success(conversation);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return StudiosResult<Guid>.Fail(ex.Message);
        }
        catch (OperatorAuditFailedException ex)
        {
            _logger.LogError(ex, "The operator audit entry for writing to a studio's owners could not be written; nothing was sent");
            return StudiosResult<Guid>.Fail(ErrorAuditFailed);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Writing to a studio's owners failed");
            return StudiosResult<Guid>.Fail(ErrorWriteFailed);
        }
    }

    public Task<StudiosResult<string?>> GetOperatorFirstNameAsync(string operatorId, CancellationToken cancellationToken)
        => RunAsync(
            operatorId,
            (sp, op, ct) => sp.GetRequiredService<FlowOS.Modules.Conversations.Application.ISupportOperatorNameReader>().ReadFirstNameAsync(op.Actor, ct),
            cancellationToken);

    public Task<StudiosResult<string?>> GetOwnerNameAsync(Guid studioId, Guid ownerAccountId, string operatorId, CancellationToken cancellationToken)
        => RunAsync(
            operatorId,
            (sp, op, ct) => sp.GetRequiredService<GetStudioOwnerNameForOperatorHandler>()
                .HandleAsync(new GetStudioOwnerNameForOperatorQuery(op, studioId, ownerAccountId), ct),
            cancellationToken);

    public Task<StudiosResult<StudioLimits>> GetLimitsAsync(Guid studioId, string operatorId, CancellationToken cancellationToken)
        => RunAsync(
            operatorId,
            async (sp, op, ct) =>
            {
                var week = SpaceOverviewCalculator.Windows(OverviewPeriod.Week, _clock.GetUtcNow(), _studioTime.Zone).Current;
                var halls = await sp.GetRequiredService<GetStudioRentableHallsForOperatorHandler>()
                    .HandleAsync(new GetStudioRentableHallsForOperatorQuery(op, studioId), ct).ConfigureAwait(false);
                var online = await sp.GetRequiredService<GetStudioOnlineClassesWeekForOperatorHandler>()
                    .HandleAsync(new GetStudioOnlineClassesWeekForOperatorQuery(op, studioId, week.FromUtc, week.ToUtc), ct).ConfigureAwait(false);
                return new StudioLimits(halls.Limit, halls.Used, online.Limit, online.Used);
            },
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
