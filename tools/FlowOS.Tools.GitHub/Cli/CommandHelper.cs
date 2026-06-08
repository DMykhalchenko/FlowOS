namespace FlowOS.Tools.GitHub.Cli;

internal static class CommandHelper
{
    public static string? GetOption(string[] args, string optionName)
    {
        var index = Array.FindIndex(args, arg => string.Equals(arg, optionName, StringComparison.OrdinalIgnoreCase));
        if (index >= 0 && index + 1 < args.Length)
        {
            return args[index + 1];
        }

        return null;
    }

    /// <summary>
    /// Resolves an option from explicit CLI args, then falls back to a config-supplied value.
    /// Explicit args always win.
    /// </summary>
    public static string? Resolve(string[] args, string optionName, string? configValue, string? hardDefault = null)
        => GetOption(args, optionName) ?? NullIfEmpty(configValue) ?? hardDefault;

    /// <summary>
    /// Collects every value of a repeatable option (e.g. <c>--label a --label b</c>).
    /// </summary>
    public static IReadOnlyList<string> GetAll(string[] args, string optionName)
    {
        var values = new List<string>();
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], optionName, StringComparison.OrdinalIgnoreCase))
                values.Add(args[i + 1]);
        }

        return values;
    }

    public static bool HasFlag(string[] args, string optionName)
    {
        return args.Any(arg => string.Equals(arg, optionName, StringComparison.OrdinalIgnoreCase));
    }

    public static bool TryGetInt(string[] args, string optionName, out int value)
    {
        value = 0;
        var raw = GetOption(args, optionName);
        return raw is not null && int.TryParse(raw, out value);
    }

    public static int ResolveInt(string[] args, string optionName, int defaultValue)
        => TryGetInt(args, optionName, out var v) ? v : defaultValue;

    private static string? NullIfEmpty(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value;
}
