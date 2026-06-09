using Spectre.Console;

namespace FlowOS.Tools.GitHub.Cli.Report;

public enum ReportSeverity
{
    Critical,
    Warning,
    Info,
    Ok,
}

/// <summary>
/// Renders CLI reports as Spectre.Console tables/panels when the terminal is interactive.
/// Commands fall back to their plain-text output when <see cref="Enabled"/> is false (piped/CI),
/// keeping machine output and `--out`/`--json-out` artifacts unchanged.
/// </summary>
public static class SpectreReportRenderer
{
    public static bool Enabled => AnsiConsole.Profile.Capabilities.Interactive;

    /// <summary>Pure: severity → Spectre colour markup name. Unit-tested.</summary>
    public static string Color(ReportSeverity severity) => severity switch
    {
        ReportSeverity.Critical => "red",
        ReportSeverity.Warning => "yellow",
        ReportSeverity.Ok => "green",
        _ => "grey",
    };

    public static void Header(string title, params (string Label, string Value)[] meta)
    {
        AnsiConsole.Write(new Rule($"[bold]{Markup.Escape(title)}[/]").LeftJustified());
        foreach (var (label, value) in meta)
            AnsiConsole.MarkupLine($"[grey]{Markup.Escape(label)}:[/] {Markup.Escape(value)}");
        AnsiConsole.WriteLine();
    }

    public static void Summary(params (string Label, string Value)[] rows)
    {
        var grid = new Grid().AddColumn().AddColumn();
        foreach (var (label, value) in rows)
            grid.AddRow($"[grey]{Markup.Escape(label)}[/]", Markup.Escape(value));
        AnsiConsole.Write(new Panel(grid).Header("Summary").RoundedBorder());
        AnsiConsole.WriteLine();
    }

    /// <summary>Renders a findings table; no-op when there are no rows.</summary>
    public static void Findings(string heading, ReportSeverity severity, IReadOnlyList<(string Id, string Detail)> rows)
    {
        if (rows.Count == 0)
            return;

        var colour = Color(severity);
        var table = new Table()
            .RoundedBorder()
            .Title($"[{colour}]{Markup.Escape(heading)} ({rows.Count})[/]");
        table.AddColumn("#");
        table.AddColumn("Detail");
        foreach (var (id, detail) in rows)
            table.AddRow(Markup.Escape(id), Markup.Escape(detail));
        AnsiConsole.Write(table);
        AnsiConsole.WriteLine();
    }

    public static void Verdict(string text, ReportSeverity severity)
    {
        var colour = Color(severity);
        AnsiConsole.Write(new Panel($"[{colour}]{Markup.Escape(text)}[/]").RoundedBorder());
    }
}
