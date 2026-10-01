using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Feed;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// #2517 — «Черга», the folded /admin/bookings/waitlist lookup form. The source's job is the read that never
// existed: who is waiting, and for what — with the person named and the class named.
public sealed class WaitlistFeedSourceTests
{
    private static readonly TenantId TenantId = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public async Task GetAsync_NamesThePersonAndTheClassTheyWaitFor()
    {
        var source = Source(Row("Daria Koval", "Vinyasa Flow", position: 2, status: "Queued"));

        var item = Assert.Single(await source.GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None));

        // A row that reads "client:… waits for slot:…" names nothing.
        Assert.Equal("Vinyasa Flow", item.Title);
        Assert.Contains("Daria Koval", item.StudioName);
        Assert.Contains("2", item.StudioName);   // …and their place in the queue
    }

    // A queue IS an order; a settled entry is not in it any more, so its position is meaningless and the row
    // says what happened instead.
    [Fact]
    public async Task GetAsync_ASettledEntry_ReadsItsOutcome_NotAQueuePosition()
    {
        var source = Source(Row("Oleh P.", "Hatha", position: 3, status: "Promoted"));

        var item = Assert.Single(await source.GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None));

        Assert.Contains("Got a place", item.StudioName);
        Assert.DoesNotContain("in queue", item.StudioName);
    }

    // A deleted slot must not render a blank title the operator cannot act on.
    [Fact]
    public async Task GetAsync_AnUnresolvableClass_SaysSo_RatherThanRenderingBlank()
    {
        var source = Source(Row("Daria Koval", classTitle: null, position: 1, status: "Queued"));

        Assert.Equal("Class no longer exists",
            Assert.Single(await source.GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None)).Title);
    }

    // Status is what places the row on the axis — the source must carry every status, not filter to queued.
    [Fact]
    public async Task GetAsync_CarriesEveryStatus_NotJustQueued()
    {
        var source = Source(
            Row("A", "Vinyasa", 1, "Queued"),
            Row("B", "Vinyasa", 2, "Promoted"),
            Row("C", "Vinyasa", 3, "Removed"));

        var items = await source.GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None);

        Assert.Equal(3, items.Count);
        Assert.Single(items.OfType<WaitlistFeedItem>(), i => i.IsQueued);
    }

    // The operator's axis is the class, not the joining: a row sits where the thing being queued for is.
    [Fact]
    public async Task GetAsync_TheRowSitsAtTheCLASS_time_NotTheJoinTime()
    {
        var classStart = Now.AddDays(3);
        var source = Source(Row("Daria Koval", "Vinyasa", 1, "Queued", classStart));

        var item = Assert.Single(await source.GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None));

        Assert.Equal(classStart, item.FeedTime);
    }

    // #5698 — a face present/absent pair: the row's subject is the client waiting.
    [Fact]
    public async Task GetAsync_AClientWithAFace_CarriesItOnTheRow()
    {
        var actorId = Guid.NewGuid();
        var row = Row("Daria Koval", "Vinyasa Flow", 2, "Queued", clientActorId: actorId);
        var source = Source(new Dictionary<Guid, string> { [actorId] = "media/daria.jpg" }, row);

        var item = Assert.Single(await source.GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None));

        Assert.Equal("media/daria.jpg", item.InstructorPhotoUrl);
    }

    [Fact]
    public async Task GetAsync_AnUnlinkedClient_HasNoFace()
    {
        var row = Row("Daria Koval", "Vinyasa Flow", 2, "Queued", clientActorId: null);

        var item = Assert.Single(await Source(row).GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None));

        Assert.Null(item.InstructorPhotoUrl);
    }

    // #6726 — a person whose name is blank (not just null) reads «Невідомий клієнт», never an empty slot before the position.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task GetAsync_ABlankClientName_FallsBackToTheUnknownClientLabel(string? name)
    {
        var item = Assert.Single(await Source(Row(name, "Vinyasa Flow", position: 1, status: "Queued"))
            .GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None));

        Assert.StartsWith(Localizer()["Achievement.UnknownClient"].Value, item.StudioName);
    }

    private static WaitlistRowView Row(
        string? clientName, string? classTitle, int position, string status, DateTimeOffset? classStart = null, Guid? clientActorId = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), clientName, classTitle,
            classStart ?? DateTimeOffset.UtcNow.AddDays(2), status, position, DateTimeOffset.UtcNow.AddDays(-1),
            ClassEndUtc: null, ClientActorId: clientActorId);

    private static WaitlistFeedSource Source(params WaitlistRowView[] rows) => Source(faces: null, rows);

    private static WaitlistFeedSource Source(IReadOnlyDictionary<Guid, string>? faces, params WaitlistRowView[] rows) =>
        new(new FakeWaitlistClient(rows), Localizer(), new FakePersonAvatarClient(faces));

    private static IStringLocalizer<PublicResource> Localizer()
    {
        var factory = new ResourceManagerStringLocalizerFactory(
            Microsoft.Extensions.Options.Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
        return new StringLocalizer<PublicResource>(factory);
    }

    private sealed class FakeWaitlistClient : IWaitlistClient
    {

        private readonly IReadOnlyList<WaitlistRowView> _rows;
        public FakeWaitlistClient(IReadOnlyList<WaitlistRowView> rows) => _rows = rows;

        public Task<IReadOnlyList<WaitlistRowView>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => Task.FromResult(_rows);

        public FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId? TeacherAsked { get; private set; }

        public Task<IReadOnlyList<WaitlistRowView>> GetForTeacherInWindowAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId teacherActorId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        {
            TeacherAsked = teacherActorId;
            return Task.FromResult(_rows);
        }

        public Task<WaitlistDto> JoinAsync(TenantId tenantId, ClientId clientId, SlotId slotId, int slotCapacity, CancellationToken ct) => throw new NotSupportedException();
        public Task<WaitlistDto?> GetEntryAsync(TenantId tenantId, ClientId clientId, SlotId slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task LeaveAsync(TenantId tenantId, WaitlistEntryId entryId, CancellationToken ct) => throw new NotSupportedException();
    }
}
