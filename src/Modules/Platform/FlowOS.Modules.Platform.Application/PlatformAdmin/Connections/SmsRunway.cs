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

    /// <summary>No days when nothing was spent in the window or no price is configured: the balance alone is shown.</summary>
    public static SmsRunway From(decimal balance, int issuedInWindow, decimal? pricePerMessage)
    {
        if (pricePerMessage is not { } price || price <= 0 || issuedInWindow <= 0)
            return new SmsRunway(balance, null);

        var perDay = issuedInWindow * price / (decimal)Window.TotalDays;
        return new SmsRunway(balance, balance <= 0 ? 0 : (int)Math.Floor(balance / perDay));
    }
}
