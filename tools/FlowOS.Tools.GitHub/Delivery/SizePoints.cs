namespace FlowOS.Tools.GitHub.Delivery;

internal static class SizePoints
{
    private static readonly IReadOnlyDictionary<string, int> Map =
        new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["XS"] = 1,
            ["S"]  = 2,
            ["M"]  = 3,
            ["L"]  = 5,
            ["XL"] = 8,
        };

    internal const int DefaultPoints = 3;

    internal static bool TryGet(string? size, out int points)
    {
        if (size is not null && Map.TryGetValue(size, out points))
            return true;

        points = 0;
        return false;
    }
}
