// SPDX-License-Identifier: Apache-2.0
using System.Text;

namespace FlowOS.Modules.CRM.Application.Imports;

// Google v2 G1 (#10255) — one pasted or uploaded table as rows of cells: a quote-aware reader (RFC 4180: a quoted cell may hold the
// delimiter, a doubled quote and a line break), the delimiter detected from the first line rather than declared, a leading BOM dropped.
// Google Contacts writes exactly this shape, so a hand-rolled Split on a comma would cut «Іваненко, Ірина» in two.
public static class ClientImportTable
{
    private static readonly char[] Candidates = ['\t', ';', ','];

    public sealed record Row(int Number, string Raw, string[] Cells);

    public static IReadOnlyList<Row> Read(string text)
    {
        text = (text ?? string.Empty).TrimStart('﻿');
        if (string.IsNullOrWhiteSpace(text))
            return [];

        var delimiter = DetectDelimiter(text);
        var rows = new List<Row>();
        var cells = new List<string>();
        var cell = new StringBuilder();
        var raw = new StringBuilder();
        var quoted = false;

        void EndCell() { cells.Add(cell.ToString().Trim()); cell.Clear(); }

        void EndRow()
        {
            EndCell();
            if (cells.Any(c => c.Length > 0))
                rows.Add(new Row(rows.Count + 1, raw.ToString().TrimEnd('\r', '\n'), [.. cells]));

            cells.Clear();
            raw.Clear();
        }

        for (var i = 0; i < text.Length; i++)
        {
            var ch = text[i];
            raw.Append(ch);

            if (quoted)
            {
                if (ch == '"' && i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); raw.Append('"'); i++; }
                else if (ch == '"') quoted = false;
                else cell.Append(ch);
                continue;
            }

            if (ch == '"' && cell.Length == 0) quoted = true;
            else if (ch == delimiter) EndCell();
            else if (ch == '\n') EndRow();
            else if (ch != '\r') cell.Append(ch);
        }

        EndRow();
        return rows;
    }

    // The candidate that occurs most often outside quotes on the first non-empty line; a tab beats «;» beats «,» on a tie, because a
    // table copied from a sheet is tab-separated and a comma is the likeliest to appear inside a name.
    private static char DetectDelimiter(string text)
    {
        var first = text.Split('\n').First(l => !string.IsNullOrWhiteSpace(l));
        var counts = Candidates.ToDictionary(c => c, _ => 0);
        var quoted = false;
        foreach (var ch in first)
        {
            if (ch == '"') quoted = !quoted;
            else if (!quoted && counts.ContainsKey(ch)) counts[ch]++;
        }

        return Candidates.OrderByDescending(c => counts[c]).First();
    }
}
