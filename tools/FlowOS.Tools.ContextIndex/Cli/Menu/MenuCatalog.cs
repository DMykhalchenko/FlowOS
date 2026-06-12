namespace FlowOS.Tools.ContextIndex.Cli.Menu;

/// <summary>
/// Declarative catalog of the commands the interactive menu exposes. Add a command by adding one
/// entry here — the menu prompts and dispatch are generic. Flags mirror the non-interactive CLI.
/// </summary>
public static class MenuCatalog
{
    // Enter accepts the shown default (writes the .md file); clear the field to print to stdout instead.
    private static MenuInput OptionalOut(string defaultPath) =>
        new("--out", "Output .md file (clear for stdout):", MenuInputKind.Path, Default: defaultPath);

    public static IReadOnlyList<MenuCommandSpec> All { get; } =
    [
        // Index
        new("Index", "Build context index", ["index", "build"], []),
        new("Index", "Validate context index", ["index", "validate"], []),

        // Guide
        new("Guide", "Build context guide", ["guide", "build"], []),

        // Diagram
        new("Diagram", "Class diagram (by module)", ["diagram"],
            [new("--module", "Module name (e.g. Scheduling):", MenuInputKind.Text),
             OptionalOut(".tmp/flowos/diagrams/class.md")]),
        new("Diagram", "Class diagram (by path)", ["diagram"],
            [new("--path", "Source directory:", MenuInputKind.Path),
             OptionalOut(".tmp/flowos/diagrams/class.md")]),
        new("Diagram", "Module dependency graph", ["diagram", "modules"],
            [OptionalOut(".tmp/flowos/diagrams/modules.md")]),
    ];

    public static IReadOnlyList<string> Groups { get; } =
        All.Select(c => c.Group).Distinct().ToList();
}
