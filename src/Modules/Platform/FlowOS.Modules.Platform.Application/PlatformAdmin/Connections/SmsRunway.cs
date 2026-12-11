// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.PlatformAdmin.Connections;

/// <summary>
/// «баланс ≈ N днів» of the SMS row (board PlatformIntegrations, owner 2026-12-11): the balance divided by the average daily spend of the
/// last seven days, the spend being the codes issued times the configured price of one message. Issued codes are an upper bound on sends
/// (<see cref="SmsSpendSummary"/>), so the days are a floor, never an overstatement.
/// </summary>
public sealed record SmsRunway(decimal? Balance, int? DaysLeft)
{
    public static readonly TimeSpan Window = TimeSpan.FromDays(7);

    public static readonly SmsRunway Unknown = new(null, null);

    /// <summary>The provider was asked and did not give a balance — refused, failing, unreachable or past the table's time budget (#12605):
    /// the row says «—» and that the balance could not be read, never the event word as if nothing were wrong.</summary>
    public static readonly SmsRunway Unavailable = new(null, null) { Failed = true };

    /// <summary>True when the balance was asked for and could not be read; false when no provider key is configured or a balance came back.</summary>
    public bool Failed { get; init; }

    /// <summary>No days when nothing was spent in the window or no price is configured: the balance alone is shown.</summary>
    public static SmsRunway From(decimal balance, int issuedInWindow, decimal? pricePerMessage)
    {
        if (pricePerMessage is not { } price || price <= 0 || issuedInWindow <= 0)
            return new SmsRunway(balance, null);

        var perDay = issuedInWindow * price / (decimal)Window.TotalDays;
        return new SmsRunway(balance, balance <= 0 ? 0 : (int)Math.Floor(balance / perDay));
    }
}
