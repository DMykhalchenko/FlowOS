using System.Xml.Linq;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #4619 — the export-ready letter must carry its download URL in the letter's own TEXT, in every
/// culture, and not only in the HTML call-to-action button.
/// </summary>
/// <remarks>
/// <para><b>Why this is a guard and not a comment.</b> The URL reaches the reader by two independent
/// routes. <c>EmailLetterComposer</c> renders it as a CTA against the configured origin — and returns
/// null when there is none, which both deploy composes make possible by declaring
/// <c>Account__BaseUrl: ${Account__BaseUrl:-}</c>. The mail then goes out as the plain-text body alone,
/// and a plain-text mail client is in the same position on every host. If that body does not carry the
/// link, the person is handed nothing — and the send still marks the notification delivered, which is
/// what completes their GDPR request. An obligation recorded as discharged against an empty message is
/// the exact failure the whole automated path exists to avoid.</para>
///
/// <para><b>The half that decays silently is the TRANSLATION.</b> The resolver falls back to the static
/// <c>Body</c> whenever the templated one is absent — by design, so a missing translation degrades to
/// text rather than to a raw <c>{DownloadUrl}</c>. So a Ukrainian letter that lost its templated body
/// would look completely normal: correct prose, no link, no error, no failing test. Only the culture
/// nobody read would be broken.</para>
/// </remarks>
public sealed class ExportReadyLetterCarriesItsLinkGuardTests
{
    private const string TemplatedBodyKey = "Email.privacy.export_ready.Body.Templated";
    private const string StaticBodyKey = "Email.privacy.export_ready.Body";
    private const string Placeholder = "{DownloadUrl}";

    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly string LocalizationDir =
        Path.Combine(RepoRoot, "src/Web/FlowOS.Web.UI/Resources/Localization");

    public static TheoryData<string> EveryCulture()
    {
        var data = new TheoryData<string>();
        foreach (var file in Directory.EnumerateFiles(LocalizationDir, "SharedResource*.resx"))
            data.Add(Path.GetFileName(file));
        return data;
    }

    [Theory]
    [MemberData(nameof(EveryCulture))]
    public void EveryCulturesTemplatedBody_CarriesTheDownloadUrl(string resxFileName)
    {
        var values = Values(resxFileName);

        Assert.True(
            values.TryGetValue(TemplatedBodyKey, out var templated),
            $"{resxFileName} has no {TemplatedBodyKey}, so this culture's export-ready letter falls back to "
            + "the static body — which carries no link. The person is told their data is ready and given "
            + "no way to fetch it, and the send still completes their privacy request (#4619).");

        Assert.Contains(Placeholder, templated, StringComparison.Ordinal);
    }

    /// <summary>
    /// The static body is the fallback, so it must not promise a link it cannot show.
    /// </summary>
    /// <remarks>
    /// Asserted structurally rather than by reading the prose: it must not contain the placeholder (which
    /// would reach the reader raw, since the resolver substitutes only in the templated body) and it must
    /// not be identical to the templated one (which would mean the two roles had been collapsed and the
    /// fallback quietly lost its reason to exist).
    /// </remarks>
    [Theory]
    [MemberData(nameof(EveryCulture))]
    public void EveryCulturesStaticBody_StaysTheParameterFreeFallback(string resxFileName)
    {
        var values = Values(resxFileName);

        Assert.True(values.TryGetValue(StaticBodyKey, out var body), $"{resxFileName} has no {StaticBodyKey}.");
        Assert.DoesNotContain(Placeholder, body, StringComparison.Ordinal);
        Assert.NotEqual(values[TemplatedBodyKey], body);
    }

    /// <summary>
    /// The guard's own control. A key of the right shape that no culture declares — without it, a reader
    /// that silently returned an empty map would satisfy nothing above and report success.
    /// </summary>
    [Fact]
    public void TheResxParse_ReadsRealKeys_AndNotOnesThatDoNotExist()
    {
        var values = Values("SharedResource.resx");

        Assert.NotEmpty(values);
        Assert.True(values.ContainsKey(TemplatedBodyKey));
        Assert.False(values.ContainsKey("Email.privacy.export_ready.Body.Invented"));
    }

    private static Dictionary<string, string> Values(string resxFileName) =>
        XDocument.Load(Path.Combine(LocalizationDir, resxFileName))
            .Root!
            .Elements("data")
            .Where(d => d.Attribute("name") is not null)
            .ToDictionary(
                d => d.Attribute("name")!.Value,
                d => d.Element("value")?.Value ?? string.Empty,
                StringComparer.Ordinal);

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
