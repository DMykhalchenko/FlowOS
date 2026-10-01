using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Booking;
using FlowOS.Web.Feed;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// #2536 — «Бронювання», the folded /admin/bookings screen (which showed nothing until a client was picked).
public sealed class BookingsFeedSourceTests
{
    private static readonly TenantId TenantId = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    [Fact]
    public async Task GetAsync_NamesTheClientAndTheClass()
    {
        var source = Source(View("Daria Koval", "Ранкова Hatha", "Confirmed"));

        var item = Assert.Single(await source.GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None));

        Assert.Equal("Ранкова Hatha", item.Title);
        Assert.Contains("Daria Koval", item.StudioName);
        Assert.Contains("Confirmed", item.StudioName);
    }

    // A booking is a COMMITMENT TO A CLASS: what matters — and what the operator can still act on — is when
    // the class is, not when someone happened to click "book".
    [Fact]
    public async Task GetAsync_TheRowSitsAtTheCLASS_time_NotTheRequestTime()
    {
        var classStart = Now.AddDays(4);
        var source = Source(View("Daria Koval", "Ранкова Hatha", "Confirmed", classStart));

        Assert.Equal(classStart,
            Assert.Single(await source.GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None)).FeedTime);
    }

    // A booking whose class has been deleted must not render a blank title the operator cannot act on.
    [Fact]
    public async Task GetAsync_AnUnresolvableClass_SaysSo_RatherThanRenderingBlank()
    {
        var source = Source(View("Daria Koval", classTitle: null, "Confirmed"));

        Assert.Equal("Class no longer exists",
            Assert.Single(await source.GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None)).Title);
    }

    [Fact]
    public async Task GetAsync_CarriesEveryStatus_AndFlagsTheCancelledOnes()
    {
        var source = Source(
            View("A", "Hatha", "Requested"),
            View("B", "Hatha", "Confirmed"),
            View("C", "Hatha", "Cancelled"));

        var items = (await source.GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None))
            .OfType<BookingFeedItem>().ToList();

        Assert.Equal(3, items.Count);
        Assert.Single(items, i => i.IsCancelled);
    }

    [Fact]
    public async Task GetAsync_EmptyWindow_IsEmpty_NotAnError()
        => Assert.Empty(await Source().GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None));

    // #5698 — a face present/absent pair: the row's subject is the client who booked.
    [Fact]
    public async Task GetAsync_AClientWithAFace_CarriesItOnTheRow()
    {
        var actorId = Guid.NewGuid();
        var view = View("Daria Koval", "Hatha", "Confirmed", clientActorId: actorId);
        var source = Source(new Dictionary<Guid, string> { [actorId] = "media/daria.jpg" }, view);

        var item = Assert.Single(await source.GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None));

        Assert.Equal("media/daria.jpg", item.InstructorPhotoUrl);
    }

    [Fact]
    public async Task GetAsync_AnUnlinkedClient_HasNoFace()
    {
        var view = View("Daria Koval", "Hatha", "Confirmed", clientActorId: null);
        var source = Source(view);

        var item = Assert.Single(await source.GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None));

        Assert.Null(item.InstructorPhotoUrl);
    }

    // #6294 — the Teacher facet asks for the TEACHER's classes (by actor), and a venue-less row — no CRM
    // client, the participant's own actor instead — renders with that actor's face and name.
    [Fact]
    public async Task GetForTeacherAsync_AsksForTheTeachersClasses_AndRendersAVenuelessRow()
    {
        var teacher = new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(Guid.NewGuid());
        var participant = Guid.NewGuid();
        var venueless = new TenantBookingView(Guid.NewGuid(), ClientId: null, Guid.NewGuid(), "Марко Бондар", "Йога у парку",
            Now.AddDays(2), "Confirmed", Now.AddDays(-1), ClientActorId: participant, TenantId: null);
        var client = new FakeBookingAdminClient([venueless]);
        var source = new BookingsFeedSource(client, Localizer(), new FakePersonAvatarClient(new Dictionary<Guid, string> { [participant] = "avatars/marko.webp" }));

        var item = Assert.Single(await source.GetForTeacherAsync(teacher, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None));

        Assert.Equal(teacher, client.TeacherAsked);
        Assert.Equal("Йога у парку", item.Title);
        Assert.Contains("Марко Бондар", item.StudioName);
        Assert.Equal("avatars/marko.webp", item.InstructorPhotoUrl);
    }

    // #6726 — a client whose name is blank (not just null) reads «Невідомий клієнт», never an empty slot before the status.
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task GetAsync_ABlankClientName_FallsBackToTheUnknownClientLabel(string? name)
    {
        var item = Assert.Single(await Source(View(name, "Hatha", "Confirmed"))
            .GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None));

        Assert.StartsWith(Localizer()["Achievement.UnknownClient"].Value, item.StudioName);
    }

    private static TenantBookingView View(string? client, string? classTitle, string status, DateTimeOffset? classStart = null, Guid? clientActorId = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), client, classTitle,
            classStart ?? DateTimeOffset.UtcNow.AddDays(2), status, DateTimeOffset.UtcNow.AddDays(-1), ClassEndUtc: null, ClientActorId: clientActorId);

    private static BookingsFeedSource Source(params TenantBookingView[] views) =>
        Source(faces: null, views);

    private static BookingsFeedSource Source(IReadOnlyDictionary<Guid, string>? faces, params TenantBookingView[] views) =>
        new(new FakeBookingAdminClient(views), Localizer(), new FakePersonAvatarClient(faces));

    private static IStringLocalizer<PublicResource> Localizer()
    {
        var factory = new ResourceManagerStringLocalizerFactory(
            Microsoft.Extensions.Options.Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
        return new StringLocalizer<PublicResource>(factory);
    }

    private sealed class FakeBookingAdminClient : IBookingAdminClient
    {
        // #4344/#5621 — production's own window, not a convenient one: a stub returning Zero would let
        // every fixture keep its cancel key and hide the gate this suite is meant to exercise.
        public Task<TimeSpan> GetCancellationWindowAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult(TimeSpan.FromHours(24));

        private readonly IReadOnlyList<TenantBookingView> _views;
        public FakeBookingAdminClient(IReadOnlyList<TenantBookingView> views) => _views = views;

        public Task<IReadOnlyList<TenantBookingView>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => Task.FromResult(_views);

        public FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId? TeacherAsked { get; private set; }

        public Task<IReadOnlyList<TenantBookingView>> GetForTeacherInWindowAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId teacherActorId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
        {
            TeacherAsked = teacherActorId;
            return Task.FromResult(_views);
        }

        // The point of the fold, as a signature: cancelling takes the REASON and nothing else. The class
        // start and the cancellation window are resolved by the client, never handed to it by a caller who
        // could choose values that make the domain's deadline check pass.
        public Task<FlowOS.Web.Booking.VenuelessCancelEligibility> GetVenuelessCancelEligibilityAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task CancelVenuelessBookingAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid bookingId, Guid slotId, string reasonCode, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<BookingDto> CancelBookingWithReasonAsync(TenantId tenantId, Guid bookingId, string reasonCode, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<PagedResult<BookingDto>> GetClientBookingsAsync(TenantId tenantId, Guid clientId, int page, int pageSize, CancellationToken ct) => throw new NotSupportedException();
        public Task<BookingDto> CreateBookingAsync(TenantId tenantId, Guid clientId, Guid slotId, int slotCapacity, CancellationToken ct) => throw new NotSupportedException();
        public Task<ClassAvailabilityDto?> GetSlotAvailabilityAsync(TenantId tenantId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<BookingDto>> GetSlotBookingsAsync(TenantId tenantId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
    }
}
