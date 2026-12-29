using System.Text.RegularExpressions;
using FlowOS.Tests.Architecture.Web;

namespace FlowOS.Tests.Architecture.Persistence;

/// <summary>
/// #7487 (DEC-277 D27-S1, the tag «Звідки») — every path that puts a person on a studio's list names the source it came from. The domain and the handlers record whatever origin they are given
/// (<c>ClientOriginTests</c>, <c>ClientOriginHandlerTests</c>); what they cannot see is a NEW creation path in the Web layer that names none, or names the wrong one. This is the census of the places
/// in <c>src/Web</c> that say <c>ClientOrigin.&lt;Source&gt;</c>, file by file: a file that starts naming an origin, stops, or changes it fails here until the list below is read and edited on purpose.
/// The anonymous walk-in and the unlinked guest are set inside the CRM module (<c>Client.CreateAnonymousVisitor</c>, <c>ResolveOrCreateUnlinkedClientHandler</c>) and are covered there.
/// </summary>
public sealed class ClientOriginCallSiteCensusTests
{
    private static readonly string RepoRoot = FindRepoRoot();

    private static readonly Dictionary<string, string[]> Expected = new(StringComparer.Ordinal)
    {
        // «ведучий за телефоном» — the conductor adds a person by phone (#6362).
        ["Attendance/ConductorPhoneAddClient.cs"] = ["ConductorPhone"],
        // The host's «Додати запис»: a new person typed at the door is the conductor's, a person who already has an account is a booking.
        ["Booking/LeaderAddClient.cs"] = ["Booking", "ConductorPhone"],
        // «запис» — the person booked a class themselves, by every door that lets them.
        ["Booking/PublicBookingEndpoints.cs"] = ["Booking"],
        ["Booking/PublicBookingGuestRegisterEndpoints.cs"] = ["Booking"],
        ["Booking/RescheduleClient.cs"] = ["Booking"],
        ["Components/Pages/Public/BookingPage.razor"] = ["Booking"],
        ["Embed/WidgetBookingClient.cs"] = ["Booking"],
        ["Scheduling/EventDetailClient.cs"] = ["Booking"],
        ["Telegram/TelegramBookingAdapter.cs"] = ["Booking"],
        // «абонемент» — a membership bought before ever booking.
        ["Memberships/GiftRedemptionClient.cs"] = ["Membership"],
        ["Memberships/MembershipInviteClient.cs"] = ["Membership"],
        ["Memberships/StudentMembershipsClient.cs"] = ["Membership"], // #13667: the owner adds a child
        ["Memberships/MembershipPurchaseClient.cs"] = ["Membership"],
        // «магазин» — a product ordered on the public shop before ever booking (#13749).
        ["Shop/PublicShopOrderClient.cs"] = ["Shop"],
        // The one-time backfill of clients that predate the tag.
        ["CRM/ClientOriginBackfillJob.cs"] = ["Booking", "Membership"],
    };

    [Fact]
    public void EveryPlaceInTheWebLayerThatNamesAClientOrigin_IsInTheCensus_WithTheSourcesItNames()
    {
        var webRoot = Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web");
        var pattern = new Regex(@"ClientOrigin\.(Booking|ConductorPhone|Guest|Manual|Membership|Import|Shop)\b", RegexOptions.Compiled);

        var found = WebSources.Enumerate(webRoot, "*.*", SearchOption.AllDirectories)
            .Where(f => (f.EndsWith(".cs", StringComparison.Ordinal) || f.EndsWith(".razor", StringComparison.Ordinal))
                && !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Select(f => (Path: Path.GetRelativePath(webRoot, f).Replace('\\', '/'), Origins: pattern.Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value).Distinct().OrderBy(o => o, StringComparer.Ordinal).ToArray()))
            .Where(x => x.Origins.Length > 0)
            .ToDictionary(x => x.Path, x => x.Origins, StringComparer.Ordinal);

        var expected = Expected.ToDictionary(e => e.Key, e => e.Value.OrderBy(o => o, StringComparer.Ordinal).ToArray(), StringComparer.Ordinal);

        var problems = new List<string>();
        foreach (var (path, origins) in found)
        {
            if (!expected.TryGetValue(path, out var want))
                problems.Add($"{path} names {string.Join("/", origins)} and is not in the census");
            else if (!want.SequenceEqual(origins))
                problems.Add($"{path} names {string.Join("/", origins)}, the census says {string.Join("/", want)}");
        }

        problems.AddRange(expected.Keys.Where(p => !found.ContainsKey(p)).Select(p => $"{p} is in the census and names no origin any more"));

        Assert.True(problems.Count == 0, "A creation path of a studio client must name its source (D27-S1): " + string.Join("; ", problems));
    }

    // The control: the scan must be able to see an origin at all — a census that matched nothing would be empty on both sides and pass.
    [Fact]
    public void TheScan_FindsTheMembershipSourceWhereTheCensusSaysItIs()
    {
        var text = File.ReadAllText(Path.Combine(RepoRoot, "src", "Web", "FlowOS.Web", "Memberships", "MembershipPurchaseClient.cs"));

        Assert.Matches(@"ClientOrigin\.Membership\b", text);
    }

    private static string FindRepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Path.GetDirectoryName(dir);

        return dir ?? throw new InvalidOperationException("Repository root (FlowOS.sln) not found above the test output.");
    }
}
