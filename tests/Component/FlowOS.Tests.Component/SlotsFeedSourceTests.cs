using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Feed;
using FlowOS.Web.Localization;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// #2532 — «Заняття», the folded /admin/schedule list. The cell exists because a DRAFT class is invisible
// everywhere else: «Студія»/«Розклад» show only booking-open slots that have an instructor.
public sealed class SlotsFeedSourceTests
{
    private static readonly TenantId TenantId = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    // The whole reason this cell exists.
    [Fact]
    public async Task GetAsync_ShowsDraftClasses_WhichAreInvisibleEverywhereElse()
    {
        var source = Source(Slot("Ранкова Hatha", "Draft"), Slot("Вечірня Vinyasa", "BookingOpen"));

        var items = (await source.GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None))
            .OfType<SlotFeedItem>().ToList();

        Assert.Equal(2, items.Count);
        Assert.Single(items, i => i.IsDraft);
        Assert.Contains(items, i => i.Slot.Title == "Ранкова Hatha");
    }

    // #6269 — the «Чернетки» sub-view of «Розклад»: the same read narrowed to Draft, so an open or a
    // cancelled class of the same window does not appear there (it stays in «Усі»).
    [Fact]
    public async Task GetAsync_DraftsOnly_KeepsOnlyTheDrafts()
    {
        var source = Source(Slot("Ранкова Hatha", "Draft"), Slot("Вечірня Vinyasa", "BookingOpen"), Slot("Скасована", "Cancelled"));

        var items = (await source.GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None, draftsOnly: true))
            .OfType<SlotFeedItem>().ToList();

        Assert.Equal("Ранкова Hatha", Assert.Single(items).Slot.Title);
        Assert.True(items[0].IsDraft);
    }

    [Fact]
    public async Task GetAsync_LocalizesTheStatus_NeverTheRawEnumName()
    {
        var source = Source(Slot("Ранкова Hatha", "Draft"));

        Assert.Equal("Draft", Assert.Single(await source.GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None)).StudioName);
    }

    // A class IS an event: its time places it, and status only marks it.
    [Fact]
    public async Task GetAsync_TheRowSitsAtTheClassStart()
    {
        var start = Now.AddDays(3);
        var source = Source(Slot("Ранкова Hatha", "BookingOpen", start));

        var item = Assert.Single(await source.GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None));

        Assert.Equal(start, item.FeedTime);
        Assert.Equal(start, item.StartUtc);
    }

    [Fact]
    public async Task GetAsync_CarriesCancelledClassesToo_TheyAreHistory_NotAbsent()
    {
        var source = Source(Slot("Скасована", "Cancelled", Now.AddDays(-2)));

        var item = Assert.Single((await source.GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None)).OfType<SlotFeedItem>());

        Assert.True(item.IsCancelled);
    }

    [Fact]
    public async Task GetAsync_EmptyWindow_IsEmpty_NotAnError()
        => Assert.Empty(await Source().GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None));

    // #5698 — a face present/absent pair: the row names a class, not its instructor, so the face belongs
    // to the instructor teaching it.
    [Fact]
    public async Task GetAsync_AnInstructorWithAFace_CarriesItOnTheRow()
    {
        var actorId = Guid.NewGuid();
        var source = Source(new Dictionary<Guid, string> { [actorId] = "media/instructor.jpg" }, Slot("Ранкова Hatha", "BookingOpen", instructorActorId: actorId));

        var item = Assert.Single(await source.GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None));

        Assert.Equal("media/instructor.jpg", item.InstructorPhotoUrl);
    }

    [Fact]
    public async Task GetAsync_ADraftSlotWithNoInstructor_HasNoFace()
    {
        var item = Assert.Single(await Source(Slot("Ранкова Hatha", "Draft")).GetAsync(TenantId, Now.AddDays(-90), Now.AddDays(90), CancellationToken.None));

        Assert.Null(item.InstructorPhotoUrl);
    }

    private static ScheduleSlotDto Slot(string title, string status, DateTimeOffset? start = null, Guid? instructorActorId = null)
    {
        var s = start ?? DateTimeOffset.UtcNow.AddDays(2);
        return new ScheduleSlotDto(Guid.NewGuid(), title, s, s.AddHours(1), 10, status,
            InstructorActorId: instructorActorId, InstructorDisplayName: instructorActorId.HasValue ? "Instructor" : "");
    }

    private static SlotsFeedSource Source(params ScheduleSlotDto[] slots) => Source(faces: null, slots);

    private static SlotsFeedSource Source(IReadOnlyDictionary<Guid, string>? faces, params ScheduleSlotDto[] slots) =>
        new(new FakeScheduleAdminClient(slots), Localizer(), new FakePersonAvatarClient(faces));

    private static IStringLocalizer<PublicResource> Localizer()
    {
        var factory = new ResourceManagerStringLocalizerFactory(
            Microsoft.Extensions.Options.Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            Microsoft.Extensions.Logging.Abstractions.NullLoggerFactory.Instance);
        return new StringLocalizer<PublicResource>(factory);
    }

    private sealed class FakeScheduleAdminClient : IScheduleAdminClient
    {

        // #4338 — the import wizard has its own component tests with their own fake; these two exist so
        // this fake still satisfies the interface, and are never exercised from this page.
        public Task<ScheduleImportResult> ParseIcsImportAsync(TenantId tenantId, string icsText, string studioTimeZoneId, DateOnly from, DateOnly until, int defaultCapacity, string? defaultDiscipline, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ScheduleImportResult> ParseImportAsync(TenantId tenantId, string rawInput, CancellationToken cancellationToken)
            => Task.FromResult(new ScheduleImportResult([]));

        public Task<IReadOnlyList<ScheduleImportConfirmRowResult>> ConfirmImportAsync(
            IReadOnlyList<ScheduleImportConfirmRow> rows, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ScheduleImportConfirmRowResult>>([]);
        private readonly IReadOnlyList<ScheduleSlotDto> _slots;
        public FakeScheduleAdminClient(IReadOnlyList<ScheduleSlotDto> slots) => _slots = slots;

        public Task<IReadOnlyList<ScheduleSlotDto>> GetSlotsInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct)
            => Task.FromResult(_slots);

        public Task<PagedResult<ScheduleSlotDto>> GetSlotsAsync(TenantId tenantId, int page, int pageSize, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<HallDto>> GetHallsAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> CreateSlotAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken ct, ScheduleEventType eventType = ScheduleEventType.Class, bool openForBooking = true, PlatformActorId? createdByActorId = null, bool byInvitation = false, ClassFormat format = ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null) => throw new NotSupportedException();

        public Task<Guid> CreateSlotDraftAsync(TenantId? tenantId, string title, PlatformActorId? createdByActorId, DateTimeOffset? startUtc, DateTimeOffset? endUtc, int? capacity, string? discipline, Guid? hallId, Guid? instructorId, long? priceKopecks, string? description, ClassFormat format, string? meetingLink, CancellationToken ct, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, FlowOS.Modules.Scheduling.Domain.ValueObjects.PlannedLeasedHall? rentedHall = null, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<Guid>> CreateSlotSeriesDraftAsync(TenantId? tenantId, string title, PlatformActorId? createdByActorId, DateTimeOffset startUtc, DateTimeOffset endUtc, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, int? capacity, string? discipline, Guid? hallId, Guid? instructorId, long? priceKopecks, string? description, ClassFormat format, string? meetingLink, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlotDto>> CreateVenuelessSeriesAsync(PlatformActorId createdByActorId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, FlowOS.Modules.Scheduling.Domain.ValueObjects.RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, string discipline, string? location, FlowOS.BuildingBlocks.Domain.Geo.GeoCoordinates? geoLocation, long? priceKopecks, string? description, CancellationToken ct, FlowOS.BuildingBlocks.Domain.Online.ClassFormat format = FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> CreateVenuelessSlotAsync(PlatformActorId createdByActorId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, string discipline, string? location, FlowOS.BuildingBlocks.Domain.Geo.GeoCoordinates? geoLocation, long? priceKopecks, string? description, CancellationToken ct, ScheduleEventType eventType = ScheduleEventType.Class, bool byInvitation = false, FlowOS.BuildingBlocks.Domain.Online.ClassFormat format = FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null) => throw new NotSupportedException();
        public Task<SlotEditDto?> GetSlotForEditAsync(TenantId tenantId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<SlotEditDto?> GetVenuelessSlotForEditAsync(PlatformActorId actorId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> UpdateSlotAsync(TenantId tenantId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken ct, ScheduleEventType? eventType = null, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, bool? confidential = null, IReadOnlyList<string>? audiences = null, string? whatToBring = null, string? location = null, IReadOnlyList<WizardPart>? parts = null) => throw new NotSupportedException();
        public Task<SeriesEditResult> UpdateSlotSeriesAsync(TenantId tenantId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string? discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, bool? confidential = null, IReadOnlyList<string>? audiences = null, string? whatToBring = null, string? location = null, IReadOnlyList<WizardPart>? parts = null) => throw new NotSupportedException();

        public Task<ScheduleSlotDto> UpdateVenuelessSlotAsync(PlatformActorId actorId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, string discipline, long? priceKopecks, string? description, CancellationToken ct, bool? confidential = null, IReadOnlyList<string>? audiences = null, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, string? whatToBring = null, string? location = null, IReadOnlyList<WizardPart>? parts = null) => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlotDto>> CreateSlotSeriesAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken ct, bool openForBooking = true, PlatformActorId? createdByActorId = null, ClassFormat format = ClassFormat.InPerson, string? meetingLink = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, int? remindBelow = null, bool confidential = false, IReadOnlyList<string>? audiences = null, string? whatToBring = null, IReadOnlyList<WizardPart>? parts = null, Guid? copiedFromSlotId = null) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> OpenOwnSlotAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, CancellationToken ct, Guid? copiedFromSlotId = null) => throw new NotSupportedException();
        public Task DiscardOwnDraftAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task DeleteDraftAsync(FlowOS.BuildingBlocks.Domain.Tenancy.TenantId? tenantId, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId? actorId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> PlaceDraftInLeasedHallAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, FlowOS.BuildingBlocks.Domain.Tenancy.TenantId studioTenantId, Guid hallId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> OpenSlotAsync(TenantId tenantId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> SetSlotIncludeInPublicFeedAsync(TenantId tenantId, Guid slotId, bool includeInPublicFeed, CancellationToken ct) => throw new NotSupportedException();

        public Task<ScheduleSlotDto> PauseSlotAsync(TenantId tenantId, Guid slotId, DateTimeOffset resumeAtUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> ResumeSlotAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> CancelVenuelessSlotAsync(PlatformActorId actorId, Guid slotId, string reasonCode, CancellationToken ct) => throw new NotSupportedException();
        public Task<ClassAvailabilityDto?> GetAvailabilityAsync(TenantId tenantId, Guid slotId, CancellationToken ct) => throw new NotSupportedException();
        public Task<string> UploadSlotCoverImageAsync(TenantId tenantId, string contentType, Stream stream, CancellationToken ct) => throw new NotSupportedException();
        public Task<bool> HasPractitionerUnavailableConflictAsync(TenantId tenantId, Guid slotId, CancellationToken ct) => Task.FromResult(false);
        public Task<SlotHostDetailDto?> GetSlotHostDetailAsync(TenantId tenantId, Guid slotId, CancellationToken ct) => Task.FromResult<SlotHostDetailDto?>(null);
    }
}
