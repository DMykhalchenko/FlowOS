// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Notifications.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Telegram.Application.PlatformAdmin;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Platform;

/// <summary>Weekly sum of SMS codes with its estimated price — an ESTIMATE, drawn with «≈» (D34-K-O2).</summary>
public sealed record WeeklySmsFigure(SmsSpendEstimate Estimate);

/// <summary>New accounts of the week. The counts are only handed out when the window is fully covered by
/// stamped registrations; otherwise the section is unknown, never a partial count read as a total.</summary>
public sealed record WeeklyNewAccounts(int Total, int WithoutPhone);

/// <summary>Bookings requested this week and the week before it — the second is what makes the panel's «+8 %» possible.</summary>
public sealed record WeeklyBookings(int ThisWeek, int PreviousWeek)
{
    /// <summary>Null when the previous week had none: a change from zero has no percentage.</summary>
    public decimal? ChangeFraction => PreviousWeek > 0 ? (decimal)(ThisWeek - PreviousWeek) / PreviousWeek : null;
}

/// <summary>Share of notifications delivered, and how many failed finally — null share when nothing was sent or failed.</summary>
public sealed record WeeklyDelivery(decimal? DeliveredShare, int FailedFinally);

/// <summary>
/// #7553 / D34-O2 — the numbers of the platform home's «Тиждень у числах» that the Platform module owns. Each is fetched
/// from a fresh child scope and fails on its own (ADR-0014), so one number's outage never blanks the others. Sums only:
/// nothing here reads or returns a subject.
/// </summary>
public interface IPlatformWeekClient
{
    Task<OperabilitySection<WeeklySmsFigure>> GetSmsAsync(CancellationToken cancellationToken);

    Task<OperabilitySection<WeeklyNewAccounts>> GetNewAccountsAsync(CancellationToken cancellationToken);

    /// <summary>Spaces that are Active now. No change figure: the platform keeps no history of how many were active a week ago.</summary>
    Task<OperabilitySection<int>> GetActiveSpacesAsync(CancellationToken cancellationToken);

    Task<OperabilitySection<WeeklyBookings>> GetBookingsAsync(CancellationToken cancellationToken);

    Task<OperabilitySection<int>> GetTelegramCodesAsync(CancellationToken cancellationToken);

    Task<OperabilitySection<WeeklyDelivery>> GetDeliveryAsync(CancellationToken cancellationToken);
}

public sealed class PlatformWeekClient : IPlatformWeekClient
{
    // The panel's fixed window (D34-O2): the last seven days, no picker — a window that moves invites «why did it change».
    public static readonly TimeSpan Window = TimeSpan.FromDays(7);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _clock;
    private readonly ILogger<PlatformWeekClient> _logger;

    public PlatformWeekClient(IServiceScopeFactory scopeFactory, TimeProvider clock, ILogger<PlatformWeekClient> logger)
    {
        _scopeFactory = scopeFactory;
        _clock = clock;
        _logger = logger;
    }

    public async Task<OperabilitySection<WeeklySmsFigure>> GetSmsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var now = _clock.GetUtcNow();
            var summary = await scope.ServiceProvider.GetRequiredService<GetSmsSpendForOperatorHandler>()
                .HandleAsync(new GetSmsSpendForOperatorQuery(now - Window, now), cancellationToken)
                .ConfigureAwait(false);
            var price = scope.ServiceProvider.GetRequiredService<ISmsPriceSource>().PricePerCodeUah;
            return OperabilitySection<WeeklySmsFigure>.Ok(new WeeklySmsFigure(SmsSpendEstimate.From(summary.IssuedCount, price)));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Counting the week's SMS codes for the platform home failed");
            return OperabilitySection<WeeklySmsFigure>.Unknown();
        }
    }

    public async Task<OperabilitySection<WeeklyNewAccounts>> GetNewAccountsAsync(CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var now = _clock.GetUtcNow();
            var from = now - Window;
            var counts = await scope.ServiceProvider.GetRequiredService<GetNewAccountCountsHandler>()
                .HandleAsync(new GetNewAccountCountsQuery(from, now), cancellationToken)
                .ConfigureAwait(false);

            // Accounts registered before the column carry no time and are in no window: until a full week of stamped
            // registrations exists, the count is a lower bound — unknown, not a smaller number.
            return counts.IsComplete(from)
                ? OperabilitySection<WeeklyNewAccounts>.Ok(new WeeklyNewAccounts(counts.Total, counts.WithoutPhone))
                : OperabilitySection<WeeklyNewAccounts>.Unknown();
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Counting the week's new accounts for the platform home failed");
            return OperabilitySection<WeeklyNewAccounts>.Unknown();
        }
    }

    public Task<OperabilitySection<int>> GetActiveSpacesAsync(CancellationToken cancellationToken) =>
        ReadAsync("active spaces", async (sp, now) =>
        {
            var counts = await sp.GetRequiredService<GetStudioStatusCountsQueryHandler>()
                .HandleAsync(new GetStudioStatusCountsQuery(), cancellationToken).ConfigureAwait(false);
            return counts.TryGetValue(TenantStatus.Active, out var active) ? active : 0;
        });

    public Task<OperabilitySection<WeeklyBookings>> GetBookingsAsync(CancellationToken cancellationToken) =>
        ReadAsync("bookings", async (sp, now) =>
        {
            var handler = sp.GetRequiredService<CountPlatformBookingsHandler>();
            var thisWeek = await handler.HandleAsync(new CountPlatformBookingsQuery(now - Window, now), cancellationToken).ConfigureAwait(false);
            var before = await handler.HandleAsync(new CountPlatformBookingsQuery(now - 2 * Window, now - Window), cancellationToken).ConfigureAwait(false);
            return new WeeklyBookings(thisWeek, before);
        });

    public Task<OperabilitySection<int>> GetTelegramCodesAsync(CancellationToken cancellationToken) =>
        ReadAsync("Telegram sign-in codes", (sp, now) => sp.GetRequiredService<CountTelegramSignInCodesHandler>()
            .HandleAsync(new CountTelegramSignInCodesQuery(now - Window, now), cancellationToken));

    public Task<OperabilitySection<WeeklyDelivery>> GetDeliveryAsync(CancellationToken cancellationToken) =>
        ReadAsync("delivery outcomes", async (sp, now) =>
        {
            var outcomes = await sp.GetRequiredService<GetNotificationDeliveryOutcomesForOperatorHandler>()
                .HandleAsync(new GetNotificationDeliveryOutcomesForOperatorQuery(now - Window, now), cancellationToken).ConfigureAwait(false);
            return new WeeklyDelivery(outcomes.DeliveredShare, outcomes.FailedFinally);
        });

    private async Task<OperabilitySection<T>> ReadAsync<T>(string what, Func<IServiceProvider, DateTimeOffset, Task<T>> read)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            return OperabilitySection<T>.Ok(await read(scope.ServiceProvider, _clock.GetUtcNow()).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogError(ex, "Reading {What} for the platform home failed", what);
            return OperabilitySection<T>.Unknown();
        }
    }
}
