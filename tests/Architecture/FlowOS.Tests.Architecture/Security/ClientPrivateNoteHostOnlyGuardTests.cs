using FlowOS.Tests.Architecture.Web;
namespace FlowOS.Tests.Architecture.Security;

/// <summary>
/// Guards #7465 / DEC-271 item 4 / DEC-257 — the private note a space keeps about a person is the space's:
/// it reaches the owner and the administrators of that space, and the person themself only through the
/// personal-data export. Never the student in the app.
/// </summary>
/// <remarks>
/// The note can reach a student only through a type or a page that names it, so the set of files that name
/// <c>PrivateNote</c> is the whole surface. A new file joining it — a student-facing DTO, a page under
/// <c>Pages/Student</c> that binds the card — fails here until someone decides, in the diff, that it is
/// host-side and adds it to the list.
/// </remarks>
public sealed class ClientPrivateNoteHostOnlyGuardTests
{
    private static readonly string[] HostSideFiles =
    [
        "src/Modules/CRM/FlowOS.Modules.CRM.Domain/Aggregates/Client.cs",
        // The host's DTO: the owner and administrators read the note through it.
        "src/Modules/CRM/FlowOS.Modules.CRM.Application/Queries/ClientDto.cs",
        // The person's own copy, once, in the personal-data export.
        "src/Modules/CRM/FlowOS.Modules.CRM.Application/Queries/ExportClientNotesQuery.cs",
        "src/Web/FlowOS.Web.Contracts/CRM/ClientCardModel.cs",
        "src/Web/FlowOS.Web/CRM/CrmAdminClient.cs",
        "src/Web/FlowOS.Web.UI/Components/Shared/CrmClientDetail.razor",
    ];

    [Fact]
    public void PrivateNote_IsNamedOnlyByHostSideFiles()
    {
        var root = FindRepoRoot();
        var allowed = HostSideFiles.Select(f => Path.GetFullPath(Path.Combine(root, f))).ToHashSet(StringComparer.Ordinal);

        var offenders = WebSources
            .Enumerate(Path.Combine(root, "src"), "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(NamesThePropertyInCode)
            .Select(Path.GetFullPath)
            .Where(f => !allowed.Contains(f))
            .Select(f => WebSources.Relative(root, f))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(
            offenders.Count == 0,
            "[PRIV-NOTE] These files name Client.PrivateNote but are not on the host-side list: "
                + string.Join(", ", offenders)
                + "\nRemediation: the note is the space's (DEC-257, DEC-271 item 4). If the file is host-side (owner or administrators), add it to HostSideFiles with its reason; a student-facing DTO or page must not carry it.");
    }

    [Fact]
    public void StudentPages_NeverBindTheClientCardNote()
    {
        var root = FindRepoRoot();
        var studentPages = Path.Combine(root, "src/Web/FlowOS.Web/Components/Pages/Student");

        // FeedPage hosts the host's clients cell, which opens ClientDetail for the OWNER of the space; that route is
        // the one place a student-folder file may name the card, and it never binds a note directly.
        var offenders = WebSources
            .Enumerate(studentPages, "*.razor", SearchOption.AllDirectories)
            .Where(NamesThePropertyInCode)
            .Select(f => WebSources.Relative(root, f))
            .ToList();

        Assert.True(offenders.Count == 0, $"[PRIV-NOTE] Student pages name PrivateNote: {string.Join(", ", offenders)}");
    }

    // A comment that mentions the name (Booking.StudentNote explains it is NOT this note) reaches nobody.
    private static bool NamesThePropertyInCode(string file) =>
        File.ReadLines(file).Any(line =>
            line.Contains("PrivateNote", StringComparison.Ordinal)
            && line.TrimStart() is var t
            && !t.StartsWith("//", StringComparison.Ordinal)
            && !t.StartsWith("*", StringComparison.Ordinal)
            && !t.StartsWith("@*", StringComparison.Ordinal));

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
