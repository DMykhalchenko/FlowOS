namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guards #2971: <c>/api</c> must stay OUT of the HTML error-page redirect.
///
/// <para>
/// <c>UseStatusCodePagesWithRedirects("/error/{0}")</c> turns a status code into <c>302 → /error/{code}</c>,
/// which is right for page navigation and wrong for anything a machine calls. A JSON client that was
/// rejected with 401 instead received <c>302 → 200 text/html</c>, so <c>fetch(...).ok</c> came back
/// <c>true</c> for a failed login and the real failure only surfaced downstream as a JSON parse error.
/// An API that reports "unauthorized" as "200 OK" is lying to every client it has.
/// </para>
/// <para>
/// This went unnoticed because the only <c>/api</c> endpoint had no caller until the Telegram Mini App
/// (#2971) became one. <c>/media</c> was exempted earlier for the identical reason — an <c>&lt;img&gt;</c>
/// must fail cleanly rather than follow a redirect — so the rule already existed; <c>/api</c> was simply
/// never added to it. The guard exists so the next person to touch this pipeline cannot quietly drop
/// either exemption.
/// </para>
/// </summary>
public sealed class ApiErrorPassthroughGuardTests
{
    private static readonly string ProgramSource = Path.Combine(
        FindRepoRoot(), "src", "Web", "FlowOS.Web", "Program.cs");

    [Theory]
    [InlineData("/api")]
    [InlineData("/media")]
    public void StatusCodePagesRedirect_DoesNotApplyTo(string exemptPrefix)
    {
        var source = File.ReadAllText(ProgramSource);

        var index = source.IndexOf("UseStatusCodePagesWithRedirects", StringComparison.Ordinal);
        Assert.True(index >= 0, "Could not locate UseStatusCodePagesWithRedirects in Program.cs.");

        // The predicate is the UseWhen(...) immediately preceding the branch registration.
        var predicateStart = source.LastIndexOf("app.UseWhen", index, StringComparison.Ordinal);
        Assert.True(predicateStart >= 0, "UseStatusCodePagesWithRedirects is no longer guarded by a UseWhen predicate.");

        var predicate = source[predicateStart..index];

        Assert.True(
            predicate.Contains($"StartsWithSegments(\"{exemptPrefix}\")", StringComparison.Ordinal),
            $"'{exemptPrefix}' is no longer exempt from the HTML error-page redirect, so a rejected " +
            $"request under it now answers 302 → 200 text/html instead of its real status code.");
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;

        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
