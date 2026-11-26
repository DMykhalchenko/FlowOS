// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Platform;

/// <summary>Weekly sum of SMS codes with its estimated price — an ESTIMATE, drawn with «≈» (D34-K-O2).</summary>
public sealed record WeeklySmsFigure(SmsSpendEstimate Estimate);

/// <summary>New accounts of the week. The counts are only handed out when the window is fully covered by
/// stamped registrations; otherwise the section is unknown, never a partial count read as a total.</summary>
public sealed record WeeklyNewAccounts(int Total, int WithoutPhone);

/// <summary>
/// #7553 / D34-O2 — the numbers of the platform home's «Тиждень у числах» that the Platform module owns. Each is fetched
/// from a fresh child scope and fails on its own (ADR-0014), so one number's outage never blanks the others. Sums only:
/// nothing here reads or returns a subject.
/// </summary>
public interface IPlatformWeekClient
{
    Task<OperabilitySection<WeeklySmsFigure>> GetSmsAsync(CancellationToken cancellationToken);

    Task<OperabilitySection<WeeklyNewAccounts>> GetNewAccountsAsync(CancellationToken cancellationToken);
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
}
