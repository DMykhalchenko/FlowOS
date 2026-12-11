// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.PlatformAdmin.Connections;

public sealed class GetSmsRunwayForOperatorHandler
{
    /// <summary>How old a held balance may be for the table: a page load does not call the provider each time.</summary>
    public static readonly TimeSpan BalanceMaxAge = TimeSpan.FromMinutes(5);

    private readonly ISmsBalanceReader _balance;
    private readonly IPlatformAdminSmsRepository _sms;

    public GetSmsRunwayForOperatorHandler(ISmsBalanceReader balance, IPlatformAdminSmsRepository sms)
    {
        _balance = balance;
        _sms = sms;
    }

    public async Task<SmsRunway> HandleAsync(GetSmsRunwayForOperatorQuery query, CancellationToken cancellationToken)
    {
        var reading = await _balance.ReadAsync(BalanceMaxAge, cancellationToken).ConfigureAwait(false);
        if (reading.Outcome is ConnectionCheckOutcome.NotConfigured)
            return SmsRunway.Unknown;
        if (reading is not { Outcome: ConnectionCheckOutcome.Ok, SmsBalance: { } balance })
            return SmsRunway.Unavailable;

        var issued = await _sms.CountIssuedAsync(query.NowUtc - SmsRunway.Window, query.NowUtc, cancellationToken).ConfigureAwait(false);
        return SmsRunway.From(balance, issued, query.PricePerMessage);
    }
}
