using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Components.Pages.Admin.Schedule;
using FlowOS.Web.CRM;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Radzen;

namespace FlowOS.Tests.Component;

public sealed class CreateSlotPageTests : FlowOSTestContext
{
    private readonly FakeScheduleAdminClient _scheduleClient = new();
    private readonly FakeBookingAdminClient _bookingClient = new();
    private readonly FakeCrmAdminClient _crmClient = new();

    public CreateSlotPageTests()
    {
        // FlowClientPicker → FlowEntityPicker → FlowDataGrid renders through Radzen.
        Services.AddRadzenComponents();
        Services.AddSingleton<IScheduleAdminClient>(_scheduleClient);
        Services.AddSingleton<IBookingAdminClient>(_bookingClient);
        Services.AddSingleton<ICrmAdminClient>(_crmClient);
        Services.AddSingleton<IPractitionerClient>(new FakePractitionerClient());
    }

    [Fact]
    public void Should_Show_Validation_Errors_When_Title_Is_Empty_On_Submit()
    {
        var cut = RenderPage();

        cut.Find("form").Submit();   // save now lives in the contextual dock; the EditForm still submits on form submit (#2065)

        Assert.Contains("Title is required", cut.Markup);
    }

    [Fact]
    public void Should_Preserve_Title_Value_When_Api_Returns_Error()
    {
        _scheduleClient.ThrowOnCreate = true;
        var cut = RenderPage();

        cut.Find("input[name=slot-title]").Change("Morning Flow");
        cut.Find("input[name=slot-capacity]").Change("10");
        cut.Find("form").Submit();   // save now lives in the contextual dock; the EditForm still submits on form submit (#2065)

        var titleInput = cut.Find("input[name=slot-title]");
        Assert.Equal("Morning Flow", titleInput.GetAttribute("value"));
        Assert.Contains("unexpected error", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Should_Navigate_To_List_After_Successful_Create()
    {
        var cut = RenderPage();

        cut.Find("input[name=slot-title]").Change("Morning Flow");
        cut.Find("input[name=slot-capacity]").Change("10");
        cut.Find("form").Submit();   // save now lives in the contextual dock; the EditForm still submits on form submit (#2065)

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.Contains("/admin/schedule", nav.Uri);
    }

    [Fact]
    public void Should_Pass_Selected_Discipline_Slug_To_CreateSlot()
    {
        var cut = RenderPage();

        cut.Find("input[name=slot-title]").Change("Morning Flow");
        cut.Find("input[name=slot-capacity]").Change("10");
        cut.Find("select[name=slot-discipline]").Change("Ashtanga Mysore");
        cut.Find("form").Submit();

        Assert.Equal("Ashtanga Mysore", _scheduleClient.LastDiscipline);
    }

    [Fact]
    public void Should_Pass_Null_Discipline_When_None_Selected()
    {
        var cut = RenderPage();

        cut.Find("input[name=slot-title]").Change("Morning Flow");
        cut.Find("input[name=slot-capacity]").Change("10");
        cut.Find("form").Submit();

        Assert.Null(_scheduleClient.LastDiscipline);
    }

    [Fact]
    public void Should_Convert_Price_Uah_To_Kopecks_On_CreateSlot()
    {
        var cut = RenderPage();

        cut.Find("input[name=slot-title]").Change("Morning Flow");
        cut.Find("input[name=slot-capacity]").Change("10");
        cut.Find("input[name=slot-price]").Change("250.50");
        cut.Find("form").Submit();

        Assert.Equal(25050, _scheduleClient.LastPriceKopecks);
    }

    [Fact]
    public void Should_Pass_Null_Price_When_Empty()
    {
        var cut = RenderPage();

        cut.Find("input[name=slot-title]").Change("Morning Flow");
        cut.Find("input[name=slot-capacity]").Change("10");
        cut.Find("form").Submit();

        Assert.Null(_scheduleClient.LastPriceKopecks);
    }

    [Fact]
    public void Should_Book_Added_Participant_Into_The_New_Slot_On_Save()
    {
        var clientId = Guid.NewGuid();
        _crmClient.ClientsByTenant[_tenantId] = [SeedClient(clientId, "Marta", "Doroshenko")];

        var cut = RenderPage();
        cut.Find("input[name=slot-title]").Change("Morning Flow");
        cut.Find("input[name=slot-capacity]").Change("10");
        AddParticipantViaPicker(cut, "Marta");
        cut.Find("form").Submit();

        var booking = Assert.Single(_bookingClient.Bookings);
        Assert.Equal(clientId, booking.ClientId);
        Assert.Equal(_scheduleClient.LastSlotId, booking.SlotId);
    }

    [Fact]
    public void Should_Block_Save_When_Participants_Exceed_Capacity()
    {
        _crmClient.ClientsByTenant[_tenantId] =
        [
            SeedClient(Guid.NewGuid(), "Marta", "Doroshenko"),
            SeedClient(Guid.NewGuid(), "Ivan", "Koval"),
        ];

        var cut = RenderPage();
        cut.Find("input[name=slot-title]").Change("Morning Flow");
        cut.Find("input[name=slot-capacity]").Change("1");
        AddParticipantViaPicker(cut, "Marta");
        AddParticipantViaPicker(cut, "Ivan");
        cut.Find("form").Submit();

        Assert.False(_scheduleClient.CreateCalled);
        Assert.Empty(_bookingClient.Bookings);
        Assert.Contains("Too many participants", cut.Markup);
    }

    [Fact]
    public void Should_Keep_Slot_And_Report_When_A_Booking_Fails()
    {
        var clientId = Guid.NewGuid();
        _crmClient.ClientsByTenant[_tenantId] = [SeedClient(clientId, "Marta", "Doroshenko")];
        _bookingClient.FailFor.Add(clientId);

        var cut = RenderPage();
        cut.Find("input[name=slot-title]").Change("Morning Flow");
        cut.Find("input[name=slot-capacity]").Change("10");
        AddParticipantViaPicker(cut, "Marta");
        cut.Find("form").Submit();

        Assert.True(_scheduleClient.CreateCalled);
        Assert.Empty(_bookingClient.Bookings);
        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.DoesNotContain("/admin/schedule", nav.Uri);
        Assert.Contains("0 of 1 booked", cut.Markup);
    }

    // ── Form variants (#2171) ────────────────────────────────────────────

    [Fact]
    public void Series_Type_Calls_Series_Path_With_Weekly_And_Default_Count()
    {
        var cut = RenderPage("series");

        cut.Find("input[name=slot-title]").Change("Weekly Flow");
        cut.Find("input[name=slot-capacity]").Change("10");
        cut.Find("form").Submit();

        Assert.True(_scheduleClient.SeriesCreated);
        Assert.False(_scheduleClient.CreateCalled);
        Assert.Equal(RecurrenceFrequency.Weekly, _scheduleClient.LastSeriesFrequency);
        Assert.Equal(8, _scheduleClient.LastSeriesCount);
        Assert.Null(_scheduleClient.LastSeriesUntil);
    }

    [Fact]
    public void Series_Type_Navigates_To_Schedule_After_Create()
    {
        var cut = RenderPage("series");

        cut.Find("input[name=slot-title]").Change("Weekly Flow");
        cut.Find("input[name=slot-capacity]").Change("10");
        cut.Find("form").Submit();

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith("/admin/schedule", nav.Uri);
    }

    [Fact]
    public void Series_Type_Renders_Recurrence_Section_And_Hides_Participants()
    {
        var cut = RenderPage("series");

        Assert.NotEmpty(cut.FindAll("input[name=series-count]"));
        Assert.Empty(cut.FindAll("button.fp-add"));
    }

    [Fact]
    public void Masterclass_Type_Uses_Single_Create_Path()
    {
        var cut = RenderPage("masterclass");

        cut.Find("input[name=slot-title]").Change("Deep Practice");
        cut.Find("input[name=slot-capacity]").Change("10");
        cut.Find("form").Submit();

        Assert.True(_scheduleClient.CreateCalled);
        Assert.False(_scheduleClient.SeriesCreated);
        Assert.Empty(cut.FindAll("input[name=series-count]"));
    }

    [Fact]
    public void Class_Type_Default_Uses_Single_Create_Path()
    {
        var cut = RenderPage("class");

        cut.Find("input[name=slot-title]").Change("Morning Flow");
        cut.Find("input[name=slot-capacity]").Change("10");
        cut.Find("form").Submit();

        Assert.True(_scheduleClient.CreateCalled);
        Assert.False(_scheduleClient.SeriesCreated);
    }

    private readonly Guid _tenantId = Guid.NewGuid();

    // Add a participant through the FlowClientPicker: open the picker via the §4a add-row, run the
    // CRM search, then click the chosen client's Select action. Mirrors GamificationPageTests.
    private void AddParticipantViaPicker(
        IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string clientName)
    {
        // The add-row toggles the picker; only open it if the search field isn't already showing
        // (the picker stays open between picks so several participants can be added).
        if (cut.FindAll("input[name=client-picker-search]").Count == 0)
            cut.Find("button.fp-add").Click();

        cut.FindAll("button").First(b => b.TextContent.Contains("Search", StringComparison.OrdinalIgnoreCase)).Click();
        cut.WaitForAssertion(() => Assert.Contains(clientName, cut.Markup));
        var row = cut.FindAll("tr").First(r => r.TextContent.Contains(clientName));
        row.QuerySelectorAll("button").First(b => b.TextContent.Contains("Select", StringComparison.OrdinalIgnoreCase)).Click();
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(string? type = null)
    {
        if (type is not null)
        {
            var nav = Services.GetRequiredService<NavigationManager>();
            nav.NavigateTo($"/admin/schedule/new?type={type}");
        }

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Admin"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim("tenant_id", _tenantId.ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateSlotPage>());
    }

    private sealed class FakeScheduleAdminClient : IScheduleAdminClient
    {
        public bool ThrowOnCreate { get; set; }

        public Task<PagedResult<ScheduleSlotDto>> GetSlotsAsync(
            TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken)
            => Task.FromResult(new PagedResult<ScheduleSlotDto>([], 0, page, pageSize));

        public Task<IReadOnlyList<HallDto>> GetHallsAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HallDto>>([]);

        public string? LastDiscipline { get; private set; }
        public long? LastPriceKopecks { get; private set; }
        public bool CreateCalled { get; private set; }
        public Guid? LastSlotId { get; private set; }

        public bool SeriesCreated { get; private set; }
        public RecurrenceFrequency? LastSeriesFrequency { get; private set; }
        public int? LastSeriesCount { get; private set; }
        public DateTimeOffset? LastSeriesUntil { get; private set; }
        public DateTimeOffset LastSeriesStart { get; private set; }

        public Task<ScheduleSlotDto> CreateSlotAsync(
            TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc,
            int capacity, Guid? hallId, string? discipline, long? priceKopecks, CancellationToken cancellationToken)
        {
            if (ThrowOnCreate)
                throw new InvalidOperationException("Unexpected error occurred.");

            CreateCalled = true;
            LastDiscipline = discipline;
            LastPriceKopecks = priceKopecks;
            LastSlotId = Guid.NewGuid();

            return Task.FromResult(new ScheduleSlotDto(
                LastSlotId.Value, title, startUtc, endUtc, capacity, "Draft"));
        }

        public Task<IReadOnlyList<ScheduleSlotDto>> CreateSlotSeriesAsync(
            TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity,
            RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount,
            Guid? hallId, string? discipline, long? priceKopecks, CancellationToken cancellationToken)
        {
            SeriesCreated = true;
            LastSeriesFrequency = frequency;
            LastSeriesCount = occurrenceCount;
            LastSeriesUntil = untilUtc;
            LastSeriesStart = startUtc;
            LastDiscipline = discipline;
            LastPriceKopecks = priceKopecks;

            var count = occurrenceCount ?? 4;
            var slots = Enumerable.Range(0, count)
                .Select(i => new ScheduleSlotDto(Guid.NewGuid(), title, startUtc.AddDays(7 * i), endUtc.AddDays(7 * i), capacity, "Draft"))
                .ToList();
            return Task.FromResult<IReadOnlyList<ScheduleSlotDto>>(slots);
        }

        public Task<ScheduleSlotDto> OpenSlotAsync(
            TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ScheduleSlotDto> CancelSlotAsync(
            TenantId tenantId, Guid slotId, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClassAvailabilityDto?> GetAvailabilityAsync(
            TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult<ClassAvailabilityDto?>(null);
    }

    private sealed class FakeBookingAdminClient : IBookingAdminClient
    {
        public List<(Guid ClientId, Guid SlotId, int SlotCapacity)> Bookings { get; } = [];

        // ClientIds that should fail booking (e.g. duplicate / class full) — the slot must survive.
        public HashSet<Guid> FailFor { get; } = [];

        public Task<BookingDto> CreateBookingAsync(
            TenantId tenantId, Guid clientId, Guid slotId, int slotCapacity, CancellationToken cancellationToken)
        {
            if (FailFor.Contains(clientId))
                throw new InvalidOperationException("booking.duplicate_active_booking");

            Bookings.Add((clientId, slotId, slotCapacity));
            return Task.FromResult(new BookingDto(
                Guid.NewGuid(), clientId, slotId, "Confirmed", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null));
        }

        public Task<PagedResult<BookingDto>> GetClientBookingsAsync(
            TenantId tenantId, Guid clientId, int page, int pageSize, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<BookingDto> CancelBookingAsync(
            TenantId tenantId, Guid bookingId, DateTimeOffset classStartUtc, TimeSpan cancellationWindow, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClassAvailabilityDto?> GetSlotAvailabilityAsync(
            TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FakeCrmAdminClient : ICrmAdminClient
    {
        public Dictionary<Guid, IReadOnlyList<ClientDto>> ClientsByTenant { get; } = [];

        public Task<PagedResult<ClientDto>> SearchClientsAsync(
            TenantId tenantId, string? searchTerm, int page, int pageSize, CancellationToken cancellationToken)
        {
            ClientsByTenant.TryGetValue(tenantId.Value, out var clients);
            clients ??= [];
            return Task.FromResult(new PagedResult<ClientDto>(clients, clients.Count, page, pageSize));
        }

        public Task<ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientCardModel?> GetClientCardAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> CreateClientAsync(TenantId tenantId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> UpdateClientAsync(TenantId tenantId, Guid clientId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> InactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> SetClientNoteAsync(TenantId tenantId, Guid clientId, string? note, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private static ClientDto SeedClient(Guid id, string firstName, string lastName) =>
        new(id, firstName, lastName, $"{firstName.ToLowerInvariant()}@example.com", null, "Active", GdprConsentGiven: true, IsErased: false);

    // The discipline selector reads the Practitioner taxonomy through the Web host; only
    // GetDisciplineTaxonomy is exercised by CreateSlotPage — the rest are unsupported stubs.
    private sealed class FakePractitionerClient : IPractitionerClient
    {
        public IReadOnlyList<DisciplineTaxonomyEntry> GetDisciplineTaxonomy() =>
        [
            new DisciplineTaxonomyEntry("Ashtanga Mysore", "Fire"),
            new DisciplineTaxonomyEntry("Yin", "Water"),
        ];

        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> ActivateProfileAsync(PractitionerProfileId profileId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDisciplinesAsync(PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> AddDisciplineAsync(PractitionerProfileId profileId, string name, string category, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> RemoveDisciplineAsync(PractitionerProfileId profileId, string name, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetAvatarAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> ClearAvatarAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PracticeQualitiesDto?> GetPracticeQualitiesAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
