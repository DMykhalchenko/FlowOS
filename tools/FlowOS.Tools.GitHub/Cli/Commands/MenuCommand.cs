using System.Diagnostics;
using FlowOS.Tools.GitHub.Cli.Menu;
using Spectre.Console;
using SysProcess = System.Diagnostics.Process;

namespace FlowOS.Tools.GitHub.Cli.Commands;

/// <summary>
/// Interactive menu (`flowos-github menu`) — a guided front-end over the existing commands.
/// It collects inputs, builds the argument vector, and re-invokes the same tool binary, so there
/// is no duplicated command logic and the GitHub token is resolved lazily by the child process
/// (only when a token-requiring command actually runs). Requires an interactive terminal.
/// </summary>
internal static class MenuCommand
{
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
            var action = AnsiConsole.Prompt(
                new SelectionPrompt<MenuAction>()
                    .Title("Choose an action:")
                    .UseConverter(MenuActionBuilder.Label)
                    .AddChoices(
                        MenuAction.WorkStart,
                        MenuAction.WorkFinish,
                        MenuAction.PrValidate,
                        MenuAction.DeployRun,
                        MenuAction.StateExport,
                        MenuAction.DriftDetect,
                        MenuAction.Quit));

            if (action == MenuAction.Quit)
                return 0;

            var selection = Collect(action);
            if (selection is null)
                continue; // cancelled

            var cmdArgs = MenuActionBuilder.Build(selection);
            AnsiConsole.MarkupLineInterpolated($"[grey]> flowos-github {string.Join(' ', cmdArgs)}[/]");

            var exit = ReinvokeSelf(cmdArgs);
            if (exit == 0)
                AnsiConsole.MarkupLine("[green]done[/]");
            else
                AnsiConsole.MarkupLineInterpolated($"[red]exited with {exit}[/]");
            AnsiConsole.WriteLine();
        }
    }

    private static MenuSelection? Collect(MenuAction action)
    {
        switch (action)
        {
            case MenuAction.WorkStart:
            case MenuAction.WorkFinish:
                return new MenuSelection(action, Issue: AskNumber("Issue number:"));

            case MenuAction.PrValidate:
                return new MenuSelection(action, Pr: AskNumber("PR number:"));

            case MenuAction.DeployRun:
                var env = AnsiConsole.Prompt(
                    new SelectionPrompt<string>().Title("Environment:").AddChoices("staging", "production"));
                var dryRun = AnsiConsole.Confirm("Dry run (preview the plan only)?", defaultValue: true);
                if (!dryRun && !AnsiConsole.Confirm(
                        $"[yellow]Really deploy to {env} for real?[/]", defaultValue: false))
                    return null;
                return new MenuSelection(action, Env: env, DryRun: dryRun);

            case MenuAction.StateExport:
            case MenuAction.DriftDetect:
                return new MenuSelection(action);

            default:
                return null;
        }
    }

    private static string AskNumber(string prompt)
        => AnsiConsole.Prompt(
            new TextPrompt<string>(prompt)
                .Validate(v => int.TryParse(v, out var n) && n > 0
                    ? ValidationResult.Success()
                    : ValidationResult.Error("[red]enter a positive number[/]")));

    /// <summary>Runs the current tool binary again with the built arguments (inherits stdio + env).</summary>
    private static int ReinvokeSelf(IReadOnlyList<string> cmdArgs)
    {
        var psi = new ProcessStartInfo { UseShellExecute = false };
        var exe = Environment.ProcessPath;

        if (exe is not null && Path.GetFileNameWithoutExtension(exe).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
        {
            // Running via `dotnet <dll>` — re-pass the entry dll.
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
