namespace FlowOS.Tools.ContextIndex.Cli.Menu;

/// <summary>
/// Builds the `flowos-context` argument vector for a menu command from collected input values —
/// the same args the non-interactive CLI takes. Pure and unit-tested; the menu dispatches the
/// result by re-invoking the tool, never duplicating command logic.
/// </summary>
public static class MenuArgBuilder
{
    /// <summary>
    /// <paramref name="values"/> is keyed by input flag. A <see cref="MenuInputKind.Flag"/> value of
    /// "true" emits just the flag; any other non-empty value emits <c>flag value</c>; empty/missing is skipped.
    /// </summary>
    public static IReadOnlyList<string> Build(MenuCommandSpec spec, IReadOnlyDictionary<string, string> values)
    {
        var args = new List<string>(spec.Args);

        foreach (var input in spec.Inputs)
        {
            if (!values.TryGetValue(input.Flag, out var value))
                continue;

            if (input.Kind == MenuInputKind.Flag)
            {
                if (string.Equals(value, "true", StringComparison.OrdinalIgnoreCase))
                    args.Add(input.Flag);
            }
            else if (!string.IsNullOrWhiteSpace(value))
            {
                args.Add(input.Flag);
                args.Add(value);
            }
        }

        return args;
    }
}
