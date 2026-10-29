// SPDX-License-Identifier: Apache-2.0
using System.Text;

namespace FlowOS.Web.Scheduling;

/// <summary>
/// The downloadable .csv for /admin/schedule/import (#9123): the parser's column order, one example row.
/// Built from the format-help strings the page already shows, so the file and the help line cannot drift.
/// </summary>
public static class ScheduleImportTemplate
{
    private const string Separator = ";";
    private const string HelpSeparator = " · ";
    private const int RequiredColumns = 6;
    private const int PriceHelpIndex = 8;

    public const string FileName = "schedule-import-template.csv";

    public static string Build(string required, string optional, string example)
    {
        var header = Split(required).Concat(Split(optional)).ToArray();
        var sample = Split(example);

        // Hall and instructor are left empty on purpose: an example name that matches nothing in the
        // studio would be the first thing the host's import flags as «не знайдено».
        var row = sample.Take(RequiredColumns)
            .Concat(["", "", sample.ElementAtOrDefault(PriceHelpIndex) ?? "", ""])
            .ToArray();

        return string.Join("\r\n", string.Join(Separator, header), string.Join(Separator, row)) + "\r\n";
    }

    // The BOM is for Excel, which otherwise opens a UTF-8 file as CP1251 and mangles the Cyrillic.
    public static string ToDataUri(string csv) =>
        "data:text/csv;charset=utf-8;base64," + Convert.ToBase64String([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(csv)]);

    private static string[] Split(string value) =>
        value.Split(HelpSeparator, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
}
