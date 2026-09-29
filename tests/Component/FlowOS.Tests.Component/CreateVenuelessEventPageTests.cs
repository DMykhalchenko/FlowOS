// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Geo;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #6479 — the venue-less (TenantId: null) sibling of CreateSlotPage's own admin/schedule/new form.
// Component (bUnit) coverage per the Feature's own test plan: minimal required fields only, no
// Hall/tenant picker rendered, discipline defaults from the practitioner's own profile.
public sealed class CreateVenuelessEventPageTests : FlowOSTestContext
{
    private readonly FakeScheduleAdminClient _scheduleClient = new();
    private readonly FakePractitionerClient _practitionerClient = new();
    private readonly Guid _actorId = Guid.NewGuid();

    public CreateVenuelessEventPageTests()
    {
        Services.AddSingleton<IScheduleAdminClient>(_scheduleClient);
        Services.AddSingleton<IPractitionerClient>(_practitionerClient);
    }

    [Fact]
    public void Renders_No_Hall_Or_Tenant_Picker()
    {
        var cut = RenderPage();

        Assert.NotEmpty(cut.FindAll("[name=event-title]")); // the page did render real fields —
        Assert.Empty(cut.FindAll("[name=event-hall]"));      // this isn't vacuously true
        Assert.Empty(cut.FindAll("[name=slot-hall]"));
        Assert.Empty(cut.FindAll("[name=slot-instructor]"));
    }

    [Fact]
    public void Renders_The_Minimal_Required_Fields()
    {
        var cut = RenderPage();

        Assert.NotEmpty(cut.FindAll("[name=event-title]"));
        Assert.NotEmpty(cut.FindAll("[name=event-location]"));
        Assert.NotEmpty(cut.FindAll("[name=event-start]"));
        Assert.NotEmpty(cut.FindAll("[name=event-end]"));
        // TS-001/#5848 — OptionPicker's own inline-chip mode carries no `name` attribute at all (chips,
        // not a native select), so Дисципліна's presence is asserted on its own markup instead.
        Assert.NotEmpty(cut.FindAll(".op-field"));
        Assert.Contains("Discipline", cut.Markup);
    }

    // #5871's own fallback pattern, applied to "follows the creator": exactly one declared discipline
    // pre-selects it rather than leaving the practitioner to pick from the full taxonomy again.
    [Fact]
    public void ExactlyOneOwnDiscipline_PreSelectsIt()
    {
        _practitionerClient.OwnProfile = MakeProfile([("Ashtanga Mysore", "Fire")]);

        var cut = RenderPage();

        // OptionPicker's own TS-001 rule: exactly one option renders as PickerMode.Static (a fact, not
        // a radiogroup) — "pre-selected" here means the static value IS that one discipline.
        cut.WaitForAssertion(() =>
            Assert.Contains("Ashtanga Mysore", cut.Find(".op-static-value").TextContent));
    }

    [Fact]
    public void Save_Calls_CreateVenuelessSlot_With_TheSignedInActorAsOwner_AndNoTenant()
    {
        _practitionerClient.OwnProfile = MakeProfile([("Hatha", "Water")]);
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".op-static-value")));
        cut.Find("[name=event-title]").Change("Ранкова практика в парку");
        cut.Find("[name=event-location]").Change("Парк Шевченка, головний вхід");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_scheduleClient.CreateVenuelessCalled);
            Assert.Equal(_actorId, _scheduleClient.LastCreatedByActorId!.Value.Value);
            Assert.Equal("Ранкова практика в парку", _scheduleClient.LastTitle);
            Assert.Equal("Парк Шевченка, головний вхід", _scheduleClient.LastLocation);
            Assert.Equal("Hatha", _scheduleClient.LastDiscipline);
            Assert.Null(_scheduleClient.LastGeoLocation);
            Assert.Equal(10, _scheduleClient.LastCapacity);
        });
    }

    [Fact]
    public void Save_WithNoDiscipline_ShowsMessage_AndDoesNotCallCreate()
    {
        var cut = RenderPage();

        cut.Find("[name=event-title]").Change("Ранкова практика");
        cut.Find("[name=event-location]").Change("Парк Шевченка");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.False(_scheduleClient.CreateVenuelessCalled);
            Assert.NotEmpty(cut.FindAll("[role=status]"));
        });
    }

    private static PractitionerProfileDto MakeProfile(IReadOnlyList<(string Name, string Category)> disciplines) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            "Test Practitioner",
            "test-practitioner",
            "Active",
            [.. disciplines.Select(d => new DisciplineDto(d.Name, d.Category, "Fire"))],
            [],
            null,
            null,
            DateTimeOffset.UtcNow);

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Practitioner"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Teacher),
            new Claim(FlowClaimTypes.PlatformActorId, _actorId.ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateVenuelessEventPage>());
    }

    private sealed class FakePractitionerClient : IPractitionerClient
    {
        public PractitionerProfileDto? OwnProfile { get; set; }

        public IReadOnlyList<DisciplineTaxonomyEntry> GetDisciplineTaxonomy() =>
        [
            new DisciplineTaxonomyEntry("Ashtanga Mysore", "Fire"),
            new DisciplineTaxonomyEntry("Hatha", "Water"),
        ];

        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(OwnProfile);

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
        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task SetSlugAsync(PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<bool> IsSlugAvailableAsync(PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetPracticeSinceAsync(PlatformActorId actorId, int? year, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetSocialLinksAsync(PlatformActorId actorId, IReadOnlyDictionary<SocialNetwork, string?> links, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetBioAsync(PlatformActorId id, string? bio, CancellationToken ct)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDefaultGalleryItemAsync(PlatformActorId actorId, string? itemRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PracticeQualitiesDto?> GetPracticeQualitiesAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FakeScheduleAdminClient : IScheduleAdminClient
    {
        public bool CreateVenuelessCalled { get; private set; }
        public PlatformActorId? LastCreatedByActorId { get; private set; }
        public string? LastTitle { get; private set; }
        public string? LastLocation { get; private set; }
        public GeoCoordinates? LastGeoLocation { get; private set; }
        public string? LastDiscipline { get; private set; }
        public int LastCapacity { get; private set; }
        public long? LastPriceKopecks { get; private set; }
        public string? LastDescription { get; private set; }

        public Task<ScheduleSlotDto> CreateVenuelessSlotAsync(PlatformActorId createdByActorId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, string discipline, string? location, GeoCoordinates? geoLocation, long? priceKopecks, string? description, CancellationToken cancellationToken)
        {
            CreateVenuelessCalled = true;
            LastCreatedByActorId = createdByActorId;
            LastTitle = title;
            LastLocation = location;
            LastGeoLocation = geoLocation;
            LastDiscipline = discipline;
            LastCapacity = capacity;
            LastPriceKopecks = priceKopecks;
            LastDescription = description;
            return Task.FromResult(new ScheduleSlotDto(Guid.NewGuid(), title, startUtc, endUtc, capacity, "BookingOpen"));
        }

        public Task<PagedResult<ScheduleSlotDto>> GetSlotsAsync(TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<HallDto>> GetHallsAsync(TenantId tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ScheduleSlotDto> CreateSlotAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, ScheduleEventType eventType = ScheduleEventType.Class, bool openForBooking = true, PlatformActorId? createdByActorId = null)
            => throw new NotSupportedException();
        public Task<SlotEditDto?> GetSlotForEditAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<SlotEditDto?> GetVenuelessSlotForEditAsync(PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ScheduleSlotDto> UpdateSlotAsync(TenantId tenantId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, ScheduleEventType? eventType = null)
            => throw new NotSupportedException();
        public Task<ScheduleSlotDto> UpdateVenuelessSlotAsync(PlatformActorId actorId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, string discipline, long? priceKopecks, string? description, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlotDto>> CreateSlotSeriesAsync(TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, Guid? hallId, string discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, bool openForBooking = true, PlatformActorId? createdByActorId = null)
            => throw new NotSupportedException();
        public Task<ScheduleSlotDto> OpenSlotAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ScheduleSlotDto> CancelSlotAsync(TenantId tenantId, Guid slotId, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ScheduleSlotDto> CancelVenuelessSlotAsync(PlatformActorId actorId, Guid slotId, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ScheduleSlotDto> SetSlotIncludeInPublicFeedAsync(TenantId tenantId, Guid slotId, bool includeInPublicFeed, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClassAvailabilityDto?> GetAvailabilityAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleSlotDto>> GetSlotsInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<string> UploadSlotCoverImageAsync(TenantId tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ScheduleImportResult> ParseImportAsync(TenantId tenantId, string rawInput, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<ScheduleImportConfirmRowResult>> ConfirmImportAsync(IReadOnlyList<ScheduleImportConfirmRow> rows, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<bool> HasPractitionerUnavailableConflictAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<SlotHostDetailDto?> GetSlotHostDetailAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
