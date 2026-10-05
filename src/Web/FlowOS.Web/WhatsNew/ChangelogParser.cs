// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text.RegularExpressions;

namespace FlowOS.Web.WhatsNew;

// Reads one docs/changelog/<YYYY>-W<WW>.md file (docs/process/project-management/changelog.md → Where it
// lives). Strict on purpose: an entry is shown to users, so a line that is not exactly `- <sentence> (#N)`
// fails the whole week rather than being guessed at or silently dropped.
public static partial class ChangelogParser
{
    [GeneratedRegex(@"^#\s+(?<year>\d{4})-W(?<week>\d{2})\s*$")]
    private static partial Regex Heading();

    [GeneratedRegex(@"^-\s+(?<text>.+?)\s+\(#(?<issue>\d+)\)\s*$")]
    private static partial Regex Bullet();

    public static ChangelogRelease Parse(string markdown)
    {
        var lines = markdown.Replace("\r\n", "\n").Split('\n');
        var heading = Heading().Match(lines.FirstOrDefault(l => !string.IsNullOrWhiteSpace(l)) ?? string.Empty);
        if (!heading.Success)
            throw new FormatException("changelog.heading_invalid");

        var year = int.Parse(heading.Groups["year"].Value, CultureInfo.InvariantCulture);
        var week = int.Parse(heading.Groups["week"].Value, CultureInfo.InvariantCulture);
        if (week is < 1 or > 53)
            throw new FormatException("changelog.week_invalid");

        var from = DateOnly.FromDateTime(ISOWeek.ToDateTime(year, week, DayOfWeek.Monday));

        var entries = new List<ChangelogEntry>();
        ChangelogAudience? current = null;
        var sawHeading = false;
        foreach (var raw in lines)
        {
            var line = raw.TrimEnd();
            if (string.IsNullOrWhiteSpace(line))
                continue;

            if (!sawHeading)
            {
                sawHeading = true;
                continue;
            }

            if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                current = line[3..].Trim() switch
                {
                    "practitioner" => ChangelogAudience.Practitioner,
                    "studio" => ChangelogAudience.Studio,
                    "client" => ChangelogAudience.Client,
                    _ => throw new FormatException("changelog.section_unknown"),
                };
                continue;
            }

            var bullet = Bullet().Match(line);
            if (current is null || !bullet.Success)
                throw new FormatException("changelog.entry_invalid");

            entries.Add(new ChangelogEntry(
                current.Value,
                bullet.Groups["text"].Value,
                int.Parse(bullet.Groups["issue"].Value, CultureInfo.InvariantCulture)));
        }

        return new ChangelogRelease($"{year}-W{week:00}", from, from.AddDays(6), entries);
    }
}
