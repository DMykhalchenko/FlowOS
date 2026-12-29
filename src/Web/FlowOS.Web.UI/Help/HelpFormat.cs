// SPDX-License-Identifier: Apache-2.0
using System.Globalization;

namespace FlowOS.Web.Help;

/// <summary>The words around an article's numbers: «4 кроки · 1 хвилина · оновлено 9 лист. 2026» (board HelpArticle).</summary>
public static class HelpFormat
{
    // The abbreviated genitive months the board writes. A table, not CultureInfo: the runtime's own abbreviations vary with the ICU build, and a date in a help article must read the same on every host.
    private static readonly string[] UkMonths =
        ["січ.", "лют.", "бер.", "квіт.", "трав.", "черв.", "лип.", "серп.", "вер.", "жовт.", "лист.", "груд."];

    private static readonly string[] EnMonths =
        ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];

    public enum PluralForm
    {
        One,
        Few,
        Many,
    }

    public static PluralForm Plural(int n, CultureInfo culture)
    {
        if (culture.TwoLetterISOLanguageName != "uk")
            return n == 1 ? PluralForm.One : PluralForm.Many;

        var tens = n % 100;
        var units = n % 10;
        if (units == 1 && tens != 11)
            return PluralForm.One;
        return units is >= 2 and <= 4 && tens is < 12 or > 14 ? PluralForm.Few : PluralForm.Many;
    }

    /// <summary>«ср, 14 жовтня, 18:00» of «Чим допомогти?» (board WaiterMenu); today and tomorrow are said by the words of <paramref name="today"/> and <paramref name="tomorrow"/>.</summary>
    public static string When(DateTimeOffset local, DateTime todayLocal, string today, string tomorrow, CultureInfo culture)
    {
        var time = local.ToString("HH:mm", CultureInfo.InvariantCulture);
        return (local.Date - todayLocal.Date).Days switch
        {
            0 => string.Format(culture, today, time),
            1 => string.Format(culture, tomorrow, time),
            _ => $"{local.ToString("ddd, d MMMM", culture)}, {time}",
        };
    }

    public static string Date(DateOnly date, CultureInfo culture)
    {
        var months = culture.TwoLetterISOLanguageName == "uk" ? UkMonths : EnMonths;
        return string.Create(CultureInfo.InvariantCulture, $"{date.Day} {months[date.Month - 1]} {date.Year}");
    }
}
