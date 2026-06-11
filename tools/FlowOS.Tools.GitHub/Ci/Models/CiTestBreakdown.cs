namespace FlowOS.Tools.GitHub.Ci.Models;

/// <summary>Test category, inferred from the test class's project/namespace prefix.</summary>
public enum CiTestCategory
{
    Unit,
    Integration,
    Component,
    Architecture,
    E2E,
    Other,
}

/// <summary>Pass/fail/skip counts for one <see cref="CiTestCategory"/>.</summary>
public sealed record CiCategoryResult(CiTestCategory Category, int Passed, int Failed, int Skipped)
{
    public int Total => Passed + Failed + Skipped;
}

/// <summary>
/// Per-category test results aggregated from the trx file(s) a CI run produces. Lets the report and
/// notification show what actually ran — unit vs integration vs component vs architecture — instead of
/// a single opaque total. <see cref="IsEmpty"/> is true when no trx was found (fall back to the
/// console-parsed totals).
/// </summary>
public sealed record CiTestBreakdown(IReadOnlyList<CiCategoryResult> Categories)
{
    public static CiTestBreakdown Empty { get; } = new([]);

    public bool IsEmpty => Categories.Count == 0;

    public int Total => Categories.Sum(c => c.Total);
    public int Passed => Categories.Sum(c => c.Passed);
    public int Failed => Categories.Sum(c => c.Failed);
    public int Skipped => Categories.Sum(c => c.Skipped);

    /// <summary>Categories with at least one test, in display order.</summary>
    public IEnumerable<CiCategoryResult> NonEmpty =>
        Categories.Where(c => c.Total > 0).OrderBy(c => c.Category);
}
