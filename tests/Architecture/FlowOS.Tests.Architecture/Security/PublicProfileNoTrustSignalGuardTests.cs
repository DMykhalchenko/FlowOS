namespace FlowOS.Tests.Architecture.Security;

/// <summary>
/// Guards #1292 / DEC-035/036/037 — the public practitioner profile (<c>/p/{slug}</c>) must expose
/// **no trust signal**: no Довіра balance, badge, or numeric trust value. Trust is self- and
/// relationship-participant-only (invariant 7). The public-profile DTO is the contract a public page
/// can render, so guarding it (plus the page itself) keeps the constitutional "no public trust
/// visualisation" rule enforced. Fails if a trust/balance member or rendering is reintroduced.
/// </summary>
public sealed class PublicProfileNoTrustSignalGuardTests
{
    private const string PublicDtoPath =
        "src/Modules/Practitioner/FlowOS.Modules.Practitioner.Application/Queries/PublicPractitionerProfileDto.cs";

    private const string PublicPagePath =
        "src/Web/FlowOS.Web/Components/Pages/Public/PractitionerPublicProfilePage.razor";

    // #13988 — what the site and the app both draw, and the answer the app gets.
    private const string PublicViewPath = "src/Web/FlowOS.Web.UI/Components/Pages/Public/TeacherView.razor";

    private const string PublicAnswerPath = "src/Web/FlowOS.Web.Contracts/Public/ITeacherPageReader.cs";

    public static TheoryData<string> PublicSurfaces() => new() { PublicDtoPath, PublicPagePath, PublicViewPath, PublicAnswerPath };

    [Theory]
    [MemberData(nameof(PublicSurfaces))]
    public void PublicProfileSurface_ExposesNoTrustSignal(string relativePath)
    {
        var content = File.ReadAllText(Path.Combine(FindRepoRoot(), relativePath));

        foreach (var token in new[] { "Trust", "Balance", "Довіра" })
        {
            Assert.False(
                content.Contains(token, StringComparison.OrdinalIgnoreCase),
                $"{Path.GetFileName(relativePath)} references '{token}' — the public practitioner "
                    + "profile must expose no trust signal (DEC-035/036/037; trust is self/participant-only).");
        }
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
