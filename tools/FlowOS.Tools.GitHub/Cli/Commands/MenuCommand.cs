using System.Diagnostics;
using FlowOS.Tools.GitHub.Cli.Menu;
using Spectre.Console;
using SysProcess = System.Diagnostics.Process;

namespace FlowOS.Tools.GitHub.Cli.Commands;

/// <summary>
/// Interactive, catalog-driven menu (`flowos-github menu`) — a guided front-end over the existing
/// commands. It collects inputs, builds the argument vector (see <see cref="MenuArgBuilder"/>), and
/// re-invokes the same tool binary, so there is no duplicated command logic and the GitHub token is
/// resolved lazily by the child process (only when a token-requiring command actually runs).
/// Requires an interactive terminal.
/// </summary>
internal static class MenuCommand
{
    private const string Quit = "Quit";

    public static int Execute(string[] args)
    {
        if (!AnsiConsole.Profile.Capabilities.Interactive)
        {
            Console.Error.WriteLine("flowos-github menu requires an interactive terminal.");
            return 1;
        }

        AnsiConsole.Write(new Rule("[bold]flowos-github[/]").LeftJustified());

        while (true)
        {
            var group = AnsiConsole.Prompt(
                new SelectionPrompt<string>()
                    .Title("Choose a group:")
                    .AddChoices([.. MenuCatalog.Groups, Quit]));

            if (group == Quit)
                return 0;

            var commands = MenuCatalog.All.Where(c => c.Group == group).ToList();
            var labels = commands.Select(c => c.Label).Append("← back").ToList();
            var chosenLabel = AnsiConsole.Prompt(
                new SelectionPrompt<string>().Title($"[grey]{group}[/] — choose a command:").AddChoices(labels));

            if (chosenLabel == "← back")
                continue;

            var spec = commands.First(c => c.Label == chosenLabel);
            var values = Collect(spec);

            var cmdArgs = MenuArgBuilder.Build(spec, values);
            AnsiConsole.MarkupLineInterpolated($"[grey]> flowos-github {string.Join(' ', cmdArgs)}[/]");

            var exit = ReinvokeSelf(cmdArgs);
            if (exit == 0)
                AnsiConsole.MarkupLine("[green]done[/]");
            else
                AnsiConsole.MarkupLineInterpolated($"[red]exited with {exit}[/]");
            AnsiConsole.WriteLine();
        }
    }

    private static Dictionary<string, string> Collect(MenuCommandSpec spec)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var input in spec.Inputs)
        {
            var value = input.Kind switch
            {
                MenuInputKind.Flag => AnsiConsole.Confirm(input.Prompt, input.DefaultOn) ? "true" : "false",
                MenuInputKind.Choice => AnsiConsole.Prompt(
                    new SelectionPrompt<string>().Title(input.Prompt).AddChoices(input.Choices ?? [])),
                MenuInputKind.Number => AskNumber(input),
                _ => AskText(input),
            };
            values[input.Flag] = value;
        }

        return values;
    }

    private static string AskNumber(MenuInput input)
    {
        var prompt = new TextPrompt<string>(input.Prompt)
            .Validate(v => int.TryParse(v, out var n) && n > 0
                ? ValidationResult.Success()
                : ValidationResult.Error("[red]enter a positive number[/]"));
        if (input.Default is not null)
            prompt.DefaultValue(input.Default);
        return AnsiConsole.Prompt(prompt);
    }

    private static string AskText(MenuInput input)
    {
        var prompt = new TextPrompt<string>(input.Prompt).AllowEmpty();
        if (input.Default is not null)
            prompt.DefaultValue(input.Default);
        return AnsiConsole.Prompt(prompt);
    }

    /// <summary>Runs the current tool binary again with the built arguments (inherits stdio + env).</summary>
    private static int ReinvokeSelf(IReadOnlyList<string> cmdArgs)
    {
        var psi = new ProcessStartInfo { UseShellExecute = false };
        var exe = Environment.ProcessPath;

        if (exe is not null && Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            psi.FileName = exe;
            psi.ArgumentList.Add(Environment.GetCommandLineArgs()[0]);
        }
        else
        {
            psi.FileName = exe ?? "flowos-github";
        }

        foreach (var a in cmdArgs)
            psi.ArgumentList.Add(a);

        try
        {
            using var proc = SysProcess.Start(psi);
            if (proc is null)
                return 1;
            proc.WaitForExit();
            return proc.ExitCode;
        }
        catch (Exception ex)
        {
            AnsiConsole.MarkupLineInterpolated($"[red]failed to run command: {ex.Message}[/]");
            return 1;
        }
    }
}
