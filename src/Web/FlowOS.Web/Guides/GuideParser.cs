// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace FlowOS.Web.Guides;

/// <summary>
/// Reads one guide file: a frontmatter block between two <c>---</c> lines (<c>slug</c> is the file name, so not a key), then a body in a small markdown subset — <c>##</c> / <c>###</c> headings, paragraphs, <c>-</c> lists,
/// pipe tables, <c>**bold**</c>, <c>[text](/path or https://…)</c> links, and three directives: <c>:::classes city=kyiv group=yoga district=podil space=slug limit=4</c>, a how-to clip <c>:::video &lt;clip&gt;</c> with its caption and a role card
/// <c>:::cta learners|teachers</c> with a heading and a sentence, the last two each closed by a <c>:::</c> line. A heading ending in <c>{faq}</c> opens the FAQ: its
/// <c>###</c> lines are the questions and the paragraphs under them the answers. Anything else throws <see cref="FormatException"/> naming the line: a half-read guide would publish a wrong page without a sound.
/// A guide with <c>status: draft</c> is parsed and kept but not served.
/// </summary>
public static class GuideParser
{
    private const string Fence = "---";

    private static string ExpandPlaces(string text, Func<string, string, string?>? placeName) =>
        PlaceToken.Replace(text, m =>
            placeName?.Invoke(m.Groups["kind"].Value, m.Groups["path"].Value)
            ?? throw new FormatException($"guide.place_unknown:{m.Value}"));
    private const string FaqMark = "{faq}";
    private const int DefaultLimit = 4;
    private const int MaxLimit = 6;
    private const string VideoMark = ":::video";
    private const string CallMark = ":::cta";
    private const string BlockEnd = ":::";

    // DEC-412 item 6: «{{district:kyiv/podil}}» in a guide's text becomes «Поділ (Подол)» from the one table of place names, so no guide spells a Russian
    // name by hand. Write it once, at the first natural mention in the introduction — never in the title, the description or a heading.
    private static readonly Regex CitySlug = new(@"\A[a-z0-9-]+\z", RegexOptions.Compiled);

    private static readonly Regex PlaceToken = new(@"\{\{(?<kind>city|district):(?<path>[a-z0-9/-]+)\}\}", RegexOptions.Compiled);

    /// <param name="placeName">Resolves a place token (<c>city</c>/<c>district</c>, <c>kyiv</c> or <c>kyiv/podil</c>) to its name with the other name in parentheses; null when the place is not in the table. With none, a token is an error.</param>
    public static Guide Parse(string slug, string text, Func<string, string, string?>? placeName = null)
    {
        text = ExpandPlaces(text, placeName);
        var lines = text.Replace("\r\n", "\n").Split('\n');
        if (lines.Length == 0 || lines[0].Trim() != Fence)
            throw new FormatException("guide.no_frontmatter");

        var close = Array.FindIndex(lines, 1, line => line.Trim() == Fence);
        if (close < 0)
            throw new FormatException("guide.frontmatter_not_closed");

        var keys = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 1; i < close; i++)
        {
            if (string.IsNullOrWhiteSpace(lines[i]))
                continue;

            var colon = lines[i].IndexOf(':');
            if (colon <= 0)
                throw Error(i + 1, "expected 'key: value'");

            var key = lines[i][..colon].Trim();
            var value = lines[i][(colon + 1)..].Trim().Trim('"');
            if (!keys.TryAdd(key, value))
                throw Error(i + 1, $"duplicate key '{key}'");
        }

        var title = Required(keys, "title");
        var description = Required(keys, "description");
        var updated = DateOnly.TryParseExact(Required(keys, "updated"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date)
            ? date
            : throw new FormatException("guide.bad_updated");
        var published = keys.GetValueOrDefault("status", "draft") switch
        {
            "published" => true,
            "draft" => false,
            _ => throw new FormatException("guide.bad_status"),
        };

        DateOnly? firstPublished = null;
        if (keys.TryGetValue("first_published", out var firstText))
            firstPublished = DateOnly.TryParseExact(firstText, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var first)
                ? first
                : throw new FormatException("guide.bad_first_published");

        string? city = null;
        if (keys.TryGetValue("city", out var cityText))
            city = CitySlug.IsMatch(cityText) ? cityText : throw new FormatException("guide.bad_city");

        var (blocks, faq) = ParseBody(lines, close + 1);
        return new Guide(slug, title, description, keys.GetValueOrDefault("kicker", string.Empty), updated, published, blocks, faq, firstPublished, city);
    }

    private static (List<GuideBlock> Blocks, List<GuideFaqItem> Faq) ParseBody(string[] lines, int start)
    {
        var blocks = new List<GuideBlock>();
        var faq = new List<GuideFaqItem>();
        var paragraph = new StringBuilder();
        var inFaq = false;
        string? question = null;
        var answer = new StringBuilder();

        void FlushParagraph(int line)
        {
            if (paragraph.Length == 0)
                return;

            var inlines = Inlines(paragraph.ToString().Trim(), line);
            blocks.Add(new GuideParagraph(inlines));
            if (inFaq && question is not null)
                answer.Append(answer.Length == 0 ? string.Empty : " ").Append(string.Concat(inlines.Select(i => i.Text)));
            paragraph.Clear();
        }

        void FlushQuestion(int line)
        {
            if (question is null)
                return;

            if (answer.Length == 0)
                throw Error(line, $"the question '{question}' has no answer");

            faq.Add(new GuideFaqItem(question, answer.ToString()));
            question = null;
            answer.Clear();
        }

        for (var i = start; i < lines.Length; i++)
        {
            var line = lines[i].TrimEnd();
            var number = i + 1;

            if (string.IsNullOrWhiteSpace(line))
            {
                FlushParagraph(number);
                continue;
            }

            if (line.StartsWith("### ", StringComparison.Ordinal))
            {
                FlushParagraph(number);
                var heading = line[4..].Trim();
                if (inFaq)
                {
                    FlushQuestion(number);
                    question = heading;
                }

                blocks.Add(new GuideHeading(3, heading));
            }
            else if (line.StartsWith("## ", StringComparison.Ordinal))
            {
                FlushParagraph(number);
                FlushQuestion(number);
                var heading = line[3..].Trim();
                inFaq = heading.EndsWith(FaqMark, StringComparison.Ordinal);
                blocks.Add(new GuideHeading(2, inFaq ? heading[..^FaqMark.Length].TrimEnd() : heading, inFaq));
            }
            else if (line.StartsWith("- ", StringComparison.Ordinal))
            {
                FlushParagraph(number);
                var items = new List<IReadOnlyList<GuideInline>> { Inlines(line[2..].Trim(), number) };
                while (i + 1 < lines.Length && lines[i + 1].StartsWith("- ", StringComparison.Ordinal))
                {
                    i++;
                    items.Add(Inlines(lines[i][2..].Trim(), i + 1));
                }

                blocks.Add(new GuideList(items));
            }
            else if (line.StartsWith('|'))
            {
                FlushParagraph(number);
                var rows = new List<string>();
                while (i < lines.Length && lines[i].TrimStart().StartsWith('|'))
                    rows.Add(lines[i++].Trim());
                i--;
                blocks.Add(Table(rows, number));
            }
            else if (line.StartsWith(":::classes", StringComparison.Ordinal))
            {
                FlushParagraph(number);
                blocks.Add(Directive(line, number));
            }
            else if (line.StartsWith(VideoMark, StringComparison.Ordinal) || line.StartsWith(CallMark, StringComparison.Ordinal))
            {
                FlushParagraph(number);
                var body = new List<string>();
                while (++i < lines.Length && lines[i].Trim() != BlockEnd)
                {
                    if (!string.IsNullOrWhiteSpace(lines[i]))
                        body.Add(lines[i].Trim());
                }

                if (i >= lines.Length)
                    throw Error(number, $"the block is not closed by a '{BlockEnd}' line");

                if (line.StartsWith(VideoMark, StringComparison.Ordinal))
                {
                    blocks.Add(Video(line, body, number));
                }
                else
                {
                    if (blocks.OfType<GuideCallBlock>().Any())
                        throw Error(number, "a guide ends with one role card, not two");
                    blocks.Add(Call(line, body, number));
                }
            }
            else if (line.StartsWith('#') || line.StartsWith(':'))
            {
                throw Error(number, "a heading is '## ' or '### ', and the directives are ':::classes', ':::video' and ':::cta'");
            }
            else
            {
                paragraph.Append(paragraph.Length == 0 ? string.Empty : " ").Append(line);
            }
        }

        FlushParagraph(lines.Length);
        FlushQuestion(lines.Length);
        return (blocks, faq);
    }

    private static GuideTable Table(List<string> rows, int line)
    {
        if (rows.Count < 3 || !rows[1].Replace("|", string.Empty).Replace("-", string.Empty).Replace(":", string.Empty).Trim().Equals(string.Empty, StringComparison.Ordinal))
            throw Error(line, "a table is a header row, a '---' row and at least one row");

        var header = Cells(rows[0]).ToList();
        var body = new List<IReadOnlyList<IReadOnlyList<GuideInline>>>();
        for (var r = 2; r < rows.Count; r++)
        {
            var cells = Cells(rows[r]).ToList();
            if (cells.Count != header.Count)
                throw Error(line + r, "a row has a different number of cells than the header");

            body.Add([.. cells.Select(c => Inlines(c, line + r))]);
        }

        return new GuideTable(header, body);
    }

    private static IEnumerable<string> Cells(string row) =>
        row.Trim().Trim('|').Split('|').Select(c => c.Trim());

    private static GuideClassesBlock Directive(string line, int number)
    {
        var args = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var part in line[":::classes".Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var eq = part.IndexOf('=');
            if (eq <= 0 || !args.TryAdd(part[..eq], part[(eq + 1)..]))
                throw Error(number, $"'{part}' is not a single key=value");
        }

        foreach (var key in args.Keys)
        {
            if (key is not ("city" or "group" or "district" or "space" or "limit"))
                throw Error(number, $"unknown key '{key}'");
        }

        if (!args.TryGetValue("city", out var city) || !args.TryGetValue("group", out var group))
            throw Error(number, ":::classes needs city= and group=");

        var limit = args.TryGetValue("limit", out var raw)
            ? (int.TryParse(raw, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= MaxLimit ? n : throw Error(number, $"limit is 1..{MaxLimit}"))
            : DefaultLimit;
        return new GuideClassesBlock(city, group, args.GetValueOrDefault("district"), args.GetValueOrDefault("space"), limit);
    }

    // :::video <clip>, then one line — the caption under the clip and its accessible name — then :::.
    private static GuideVideoBlock Video(string line, List<string> body, int number)
    {
        var args = line[VideoMark.Length..].Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (args.Length != 1)
            throw Error(number, ":::video names one clip");

        if (!GuideClips.Known.Contains(args[0]))
            throw Error(number, $"unknown clip '{args[0]}'");

        return body.Count == 1
            ? new GuideVideoBlock(args[0], body[0])
            : throw Error(number, ":::video has one line, its caption");
    }

    // :::cta learners|teachers|spaces, then two lines — the card's heading and its sentence — then :::.
    private static GuideCallBlock Call(string line, List<string> body, int number)
    {
        var audience = line[CallMark.Length..].Trim() switch
        {
            "learners" => GuideAudience.Learners,
            "teachers" => GuideAudience.Teachers,
            "spaces" => GuideAudience.Spaces,
            var other => throw Error(number, $"':::cta' is for 'learners', 'teachers' or 'spaces', not '{other}'"),
        };

        return body.Count == 2
            ? new GuideCallBlock(audience, body[0], body[1])
            : throw Error(number, ":::cta has two lines, a heading and a sentence");
    }

    private static List<GuideInline> Inlines(string text, int line)
    {
        var result = new List<GuideInline>();
        var plain = new StringBuilder();
        var i = 0;

        void Flush()
        {
            if (plain.Length == 0)
                return;
            result.Add(new GuideInline(plain.ToString()));
            plain.Clear();
        }

        while (i < text.Length)
        {
            if (text.AsSpan(i).StartsWith("**"))
            {
                var end = text.IndexOf("**", i + 2, StringComparison.Ordinal);
                if (end < 0)
                    throw Error(line, "an unclosed '**'");

                Flush();
                result.Add(new GuideInline(text[(i + 2)..end], Bold: true));
                i = end + 2;
            }
            else if (text[i] == '[')
            {
                var mid = text.IndexOf("](", i, StringComparison.Ordinal);
                var end = mid < 0 ? -1 : text.IndexOf(')', mid);
                if (mid < 0 || end < 0)
                    throw Error(line, "an unclosed link");

                var href = text[(mid + 2)..end];
                if (!(href.StartsWith('/') && !href.StartsWith("//", StringComparison.Ordinal)) && !href.StartsWith("https://", StringComparison.Ordinal))
                    throw Error(line, $"a link goes to a path of FlowOS or to https://, not '{href}'");

                Flush();
                result.Add(new GuideInline(text[(i + 1)..mid], Href: href));
                i = end + 1;
            }
            else
            {
                plain.Append(text[i++]);
            }
        }

        Flush();
        return result;
    }

    private static string Required(Dictionary<string, string> keys, string key) =>
        keys.TryGetValue(key, out var value) && value.Length > 0 ? value : throw new FormatException($"guide.missing_{key}");

    private static FormatException Error(int line, string message) => new($"guide line {line}: {message}");
}
