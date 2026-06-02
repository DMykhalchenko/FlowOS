namespace FlowOS.Tools.ContextIndex.Cli;

internal static class CommandHelper
{
    public static string? GetOption(string[] args, string optionName)
    {
        var index = Array.FindIndex(args, arg => string.Equals(arg, optionName, StringComparison.OrdinalIgnoreCase));
        if (index >= 0 && index + 1 < args.Length)
            return args[index + 1];

        return null;
    }

    public static bool HasFlag(string[] args, string optionName)
        => args.Any(arg => string.Equals(arg, optionName, StringComparison.OrdinalIgnoreCase));

    public static string[] GetMultiOption(string[] args, string optionName)
    {
        var values = new List<string>();
        for (var i = 0; i < args.Length - 1; i++)
        {
            if (string.Equals(args[i], optionName, StringComparison.OrdinalIgnoreCase))
                values.Add(args[i + 1]);
        }

        return values.ToArray();
    }
}
