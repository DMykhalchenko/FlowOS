using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Pages.Admin.Schedule;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class CreateSlotPageTests : FlowOSTestContext
{
    private readonly FakeScheduleAdminClient _scheduleClient = new();

    public CreateSlotPageTests()
    {
        Services.AddSingleton<IScheduleAdminClient>(_scheduleClient);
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

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var tenantId = Guid.NewGuid();
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Admin"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim("tenant_id", tenantId.ToString())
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

        public Task<ScheduleSlotDto> CreateSlotAsync(
            TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc,
            int capacity, Guid? hallId, string? discipline, long? priceKopecks, CancellationToken cancellationToken)
        {
            if (ThrowOnCreate)
                throw new InvalidOperationException("Unexpected error occurred.");

            LastDiscipline = discipline;
            LastPriceKopecks = priceKopecks;

            return Task.FromResult(new ScheduleSlotDto(
                Guid.NewGuid(), title, startUtc, endUtc, capacity, "Draft"));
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
