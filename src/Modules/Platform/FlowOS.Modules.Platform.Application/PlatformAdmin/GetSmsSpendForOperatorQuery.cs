// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

/// <summary>
/// How many OTP/SMS codes <c>PhoneVerificationCode</c> issued in the window, for #5988's operator
/// operability view. Not tenant-scoped data (<c>PhoneVerificationCode</c> is <c>IPlatformGlobal</c> — the
/// subject is a phone, not a studio), so there is no tenant to cross; kept in this folder purely to sit
/// alongside the rest of the backoffice's platform-admin reads.
/// </summary>
public sealed record GetSmsSpendForOperatorQuery(DateTimeOffset FromUtc, DateTimeOffset ToUtc);

/// <param name="IssuedCount">Rows minted in the window — an upper bound on SMS actually sent: a mint whose
/// send then failed (<c>TurboSmsSender.SendAsync</c> returning false) still leaves an issued row, and
/// TurboSMS bills nothing for a send it never accepted.</param>
public sealed record SmsSpendSummary(int IssuedCount);

public sealed class GetSmsSpendForOperatorHandler
{
    private readonly IPlatformAdminSmsRepository _sms;

    public GetSmsSpendForOperatorHandler(IPlatformAdminSmsRepository sms) => _sms = sms;

    public async Task<SmsSpendSummary> HandleAsync(GetSmsSpendForOperatorQuery query, CancellationToken cancellationToken)
    {
        var count = await _sms.CountIssuedAsync(query.FromUtc, query.ToUtc, cancellationToken).ConfigureAwait(false);
        return new SmsSpendSummary(count);
    }
}

public interface IPlatformAdminSmsRepository
{
    /// <summary>Every purpose combined (sign-in, registration, forgot-password, account-key change) —
    /// this view answers "how much SMS traffic", not "which door caused it".</summary>
    Task<int> CountIssuedAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);

    /// <summary>When the newest code was issued (DEC-321, #7585: the SMS provider's «last event»); null when none ever was.</summary>
    Task<DateTimeOffset?> LastIssuedAtAsync(CancellationToken cancellationToken);
}
