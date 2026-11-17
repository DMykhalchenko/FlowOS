// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Identity;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Booking;

/// <summary>
/// The words and the arithmetic of the guest booking's code step (DEC-282 items 3–4, D28-C1/C2), shared by the three pages
/// that draw it so «ще 2 спроби» and «через 0:42» are said once.
/// </summary>
public static class PhoneCodeCopy
{
    public const string IncorrectKey = "auth.phone_otp_incorrect";
    public const string AttemptsExceededKey = "auth.phone_otp_attempts_exceeded";

    /// <summary>The query value a door redirect carries is anybody's: only 0..max of the purpose means anything.</summary>
    public static int? ParseAttemptsLeft(string? value) =>
        int.TryParse(value, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var left)
        && left <= PhoneOtpPolicy.UnauthenticatedBookingMaxAttempts
            ? left
            : null;

    /// <summary>«Код не підходить · ще 2 спроби» — the form follows the count (Ukrainian one / few / many).</summary>
    public static string AttemptsLeftText(IStringLocalizer localizer, int attemptsLeft)
    {
        var key = (attemptsLeft % 10, attemptsLeft % 100) switch
        {
            (1, not 11) => "Booking.Guest.Code.AttemptsOne",
            ( >= 2 and <= 4, not (>= 12 and <= 14)) => "Booking.Guest.Code.AttemptsFew",
            _ => "Booking.Guest.Code.AttemptsMany",
        };
        return localizer[key, attemptsLeft];
    }

    /// <summary>0:42 — minutes and seconds, the seconds always two digits.</summary>
    public static string Countdown(int seconds) =>
        $"{seconds / 60}:{seconds % 60:00}";

    /// <summary>The moment the next send is allowed: now plus the interval the server states, or its policy interval after a fresh send.</summary>
    public static DateTimeOffset AvailableAfter(TimeProvider clock, int? retryAfterSeconds = null) =>
        clock.GetUtcNow().Add(retryAfterSeconds is { } s and > 0
            ? TimeSpan.FromSeconds(s)
            : PhoneOtpPolicy.UnauthenticatedBookingResendInterval);
}
