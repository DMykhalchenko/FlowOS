// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Web.Notifications.Letter;

/// <summary>
/// The Subject line of a message: the heading and the subject of the matter — «Оплату отримано · Вечірня віньяса, вт 19:00» (D42-E2, DEC-337).
/// The letter's own headline stays the heading alone; only the header of the message carries the matter, because the inbox list is where a person
/// decides which of ten letters from one space to open.
/// </summary>
internal static partial class EmailLetterSubject
{
    private const string ClassNameKey = "ClassName";
    private const string WhenKey = "When";

    /// <summary>
    /// The heading with the class (and its time, when the request carries one) after a middle dot — or the heading unchanged when the request
    /// names no class, or the heading already names it (a template that substitutes `{ClassName}` into its own subject must not say it twice).
    /// </summary>
    internal static string Of(string heading, IReadOnlyDictionary<string, string>? parameters)
    {
        if (parameters is null || !parameters.TryGetValue(ClassNameKey, out var className) || string.IsNullOrWhiteSpace(className))
            return heading;

        var matter = Flatten(className);
        if (heading.Contains(matter, StringComparison.OrdinalIgnoreCase))
            return heading;

        if (parameters.TryGetValue(WhenKey, out var when) && !string.IsNullOrWhiteSpace(when))
            matter = $"{matter}, {Flatten(when)}";

        return $"{heading} · {matter}";
    }

    // A class name is typed by a person and goes into a mail header: MailMessage.Subject refuses a CR or LF, and a refused subject is a letter
    // that is never delivered. Every run of whitespace, line breaks included, becomes one space.
    private static string Flatten(string value) => WhitespaceRun().Replace(value, " ").Trim();

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRun();
}
