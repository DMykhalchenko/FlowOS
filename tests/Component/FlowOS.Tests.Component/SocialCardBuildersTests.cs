using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using FlowOS.Web.SEO.SocialCards;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #7545: what each page type puts on its card, and only that. The builders take the public DTOs the pages already read — none takes a student, a booking or a payment — and a page and its
// endpoint source call the same builder, so the URL a page prints is the one the endpoint accepts.
public sealed class SocialCardBuildersTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("0b5d6a56-2c36-4d2a-9d5a-3b7f2a1c9e10"));
    private static readonly StudioTime Studio = new(new ConfigurationBuilder().Build());

    private static StudioPublicHome Home(string? locality = "Поділ", string? street = "вул. Сагайдачного, 12", string? logo = null, IReadOnlyList<string>? gallery = null) =>
        new("Студія «Лотос»", "lotos", street, locality, "+380441234567", null, [], [], [], LogoRef: logo, GalleryImages: gallery);

    private static PublicSlotDetail Slot(bool confidential = false, long? price = 40_000, string? instructor = "Олена Коваль", bool nameable = true, string? image = null) =>
        new(Guid.NewGuid(), "Ранкова хатха-йога", new DateTimeOffset(2026, 11, 29, 7, 30, 0, TimeSpan.Zero), new DateTimeOffset(2026, 11, 29, 8, 30, 0, TimeSpan.Zero),
            10, 4, "Студія «Лотос»", Tenant, SlotOwner.Studio(Tenant), price, null, image,
            InstructorName: instructor, InstructorNameableInMarkup: nameable, Confidential: confidential);

    [Fact]
    public void ASpace_ShowsItsName_WhereItIs_AndAPhoto_NeverATelephoneOrATeacher()
    {
        var model = SocialCardBuilders.Space(Home(gallery: ["/media/g1", "/media/g2"], logo: "logo-1"));

        Assert.Equal(SocialCardKind.Space, model.Kind);
        Assert.Equal("Простір", model.Eyebrow);
        Assert.Equal("Студія «Лотос»", model.Title);
        Assert.Equal(["Поділ", "вул. Сагайдачного, 12"], model.Lines);
        Assert.Equal("g1", model.PhotoRef);
        Assert.DoesNotContain(model.Lines, l => l.Contains("+380"));
    }

    [Fact]
    public void ASpaceWithoutAGallery_UsesItsLogo_AndWithoutEither_HasNoPhoto()
    {
        Assert.Equal("logo-1", SocialCardBuilders.Space(Home(logo: "logo-1")).PhotoRef);
        Assert.Null(SocialCardBuilders.Space(Home()).PhotoRef);
        Assert.Empty(SocialCardBuilders.Space(Home(locality: null, street: " ")).Lines);
    }

    [Fact]
    public void AnInstructor_ShowsTheNameTheDirectionsTheCity_AndTheInitialsStandInForAMissingPhoto()
    {
        var profile = new PublicPractitionerProfileDto(
            Guid.NewGuid(), Guid.NewGuid(), "Олена Коваль", "olena", [new DisciplineDto("Хатха-йога", "Yoga", "Wood"), new DisciplineDto("Пілатес", "Pilates", "Wood"), new DisciplineDto("Медитація", "Mind", "Wood"), new DisciplineDto("Четверте", "X", "Wood")],
            [], "Біо, яке на картці не потрібне", City: "Київ");

        var model = SocialCardBuilders.Instructor(profile, null);

        Assert.Equal(SocialCardKind.Instructor, model.Kind);
        Assert.Equal("Викладач", model.Eyebrow);
        Assert.Equal("Олена Коваль", model.Title);
        Assert.Equal(["Хатха-йога · Пілатес · Медитація", "Київ"], model.Lines);
        Assert.Equal("ОК", model.Initials);
        Assert.Null(model.PhotoRef);
        Assert.Equal("av-1", SocialCardBuilders.Instructor(profile, "/media/av-1").PhotoRef);
    }

    [Fact]
    public void AnEvent_ShowsTheDateOnTheStudiosClock_WhoAndWhere_AndThePrice()
    {
        var model = SocialCardBuilders.Event(Slot(image: "/media/hall-1"), Studio)!;

        Assert.Equal(SocialCardKind.Event, model.Kind);
        Assert.Equal("Заняття", model.Eyebrow);
        Assert.Equal("Ранкова хатха-йога", model.Title);
        Assert.Equal("hall-1", model.PhotoRef);
        Assert.Equal(3, model.Lines.Count);
        Assert.Contains("29", model.Lines[0]);
        Assert.Contains("листопада", model.Lines[0]);
        Assert.Equal("Олена Коваль · Студія «Лотос»", model.Lines[1]);
        Assert.Equal("400" + " " + "₴", model.Lines[2]);
    }

    [Fact]
    public void AFreeEvent_SaysFree_AnUnpricedOneSaysNothingOfPrice_AnUnnameableTeacherIsNotNamed()
    {
        Assert.Equal("Безкоштовно", SocialCardBuilders.Event(Slot(price: 0), Studio)!.Lines[^1]);
        Assert.Equal(2, SocialCardBuilders.Event(Slot(price: null), Studio)!.Lines.Count);
        Assert.Equal("Студія «Лотос»", SocialCardBuilders.Event(Slot(nameable: false), Studio)!.Lines[1]);
    }

    // R1 (#7673): a confidential class is on no public surface, so it has no card.
    [Fact]
    public void AConfidentialEvent_HasNoCard() =>
        Assert.Null(SocialCardBuilders.Event(Slot(confidential: true), Studio));

    private static EventDetailViewModel Venueless(string status = "BookingOpen", bool confidential = false, Guid? tenantId = null, string teacher = "Олена Коваль", string? teacherSlug = "olena", long? price = 40_000, string? cover = null) =>
        new(Guid.NewGuid(), "Ранкова практика в парку", new DateTimeOffset(2026, 11, 29, 7, 30, 0, TimeSpan.Zero), new DateTimeOffset(2026, 11, 29, 8, 30, 0, TimeSpan.Zero),
            string.Empty, tenantId, teacher, null, 10, 3, status, null, price, CoverImageUrl: cover, InstructorProfileSlug: teacherSlug, Confidential: confidential);

    // #11351: a venue-less class has no studio, so the line that says who is the teacher — by name only when the public profile is linkable.
    [Fact]
    public void AVenuelessEvent_ShowsTheDate_TheLinkableTeacher_ThePrice_AndTheCover()
    {
        var model = SocialCardBuilders.VenuelessEvent(Venueless(cover: "/media/cover-1"), Studio)!;

        Assert.Equal(SocialCardKind.Event, model.Kind);
        Assert.Equal("Ранкова практика в парку", model.Title);
        Assert.Equal("cover-1", model.PhotoRef);
        Assert.Equal(3, model.Lines.Count);
        Assert.Contains("листопада", model.Lines[0]);
        Assert.Equal("Олена Коваль", model.Lines[1]);
        Assert.Equal("400" + " " + "₴", model.Lines[2]);
    }

    [Fact]
    public void AVenuelessEvent_NamesNoTeacherWhoseProfileIsNotLinkable_AndSaysFreeOrNothingOfPrice()
    {
        Assert.Equal(2, SocialCardBuilders.VenuelessEvent(Venueless(teacherSlug: null), Studio)!.Lines.Count);
        Assert.Equal(2, SocialCardBuilders.VenuelessEvent(Venueless(teacher: " "), Studio)!.Lines.Count);
        Assert.Equal("Безкоштовно", SocialCardBuilders.VenuelessEvent(Venueless(price: 0), Studio)!.Lines[^1]);
        Assert.Equal(2, SocialCardBuilders.VenuelessEvent(Venueless(price: null), Studio)!.Lines.Count);
    }

    // R1 (#7673): a confidential class is on no public surface; a draft, cancelled or paused class is not a door to book; a tenant-owned class has its own page.
    [Theory]
    [InlineData("BookingOpen", true, false)]
    [InlineData("Draft", false, false)]
    [InlineData("Cancelled", false, false)]
    [InlineData("Paused", false, false)]
    [InlineData("BookingOpen", false, true)]
    public void AVenuelessEvent_HasNoCard_WhenConfidential_NotOpenForBooking_OrTenantOwned(string status, bool confidential, bool tenantOwned) =>
        Assert.Null(SocialCardBuilders.VenuelessEvent(Venueless(status, confidential, tenantOwned ? Guid.NewGuid() : null), Studio));

    // The three builders take public DTOs only: nothing of a student, a booking or a payment can be passed in.
    [Fact]
    public void NoBuilder_TakesAStudentABookingOrAPayment()
    {
        var parameterTypes = typeof(SocialCardBuilders).GetMethods(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public)
            .Where(m => m.DeclaringType == typeof(SocialCardBuilders) && !m.IsSpecialName)
            .SelectMany(m => m.GetParameters()).Select(p => p.ParameterType.Name).Distinct().OrderBy(n => n).ToArray();

        Assert.DoesNotContain(parameterTypes, n => n.Contains("Student", StringComparison.OrdinalIgnoreCase) || n.Contains("Booking", StringComparison.OrdinalIgnoreCase) || n.Contains("Payment", StringComparison.OrdinalIgnoreCase) || n.Contains("Client", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("/media/abc", "abc")]
    [InlineData("abc", "abc")]
    [InlineData("https://elsewhere.example/x.jpg", null)]
    [InlineData("  ", null)]
    [InlineData(null, null)]
    public void AMediaRef_IsTakenFromAPathOrABareRef_NeverFromAnotherOrigin(string? input, string? expected) =>
        Assert.Equal(expected, SocialCardBuilders.MediaRefOf(input));

    [Theory]
    [InlineData("Олена Коваль", "ОК")]
    [InlineData("олена", "О")]
    [InlineData("  Anna  Maria  Lee ", "AM")]
    [InlineData("", null)]
    [InlineData("🙂", null)]
    public void TheInitials_AreTheFirstLettersOfTheFirstTwoWords(string name, string? expected) =>
        Assert.Equal(expected, SocialCardBuilders.Initials(name));

    // ── the sources ─────────────────────────────────────────────────────────────────────────────

    [Fact]
    public async Task TheEventSource_ReadsAVenuelessSlotByItsBareId_AndNoCardForAConfidentialOrMissingOne()
    {
        var open = Venueless();
        var secret = Venueless(confidential: true);
        var detail = NSubstitute.Substitute.For<IEventDetailClient>();
        detail.GetAsync(open.SlotId, Arg.Any<CancellationToken>()).Returns(open);
        detail.GetAsync(secret.SlotId, Arg.Any<CancellationToken>()).Returns(secret);
        var provider = new ServiceCollection().AddSingleton(detail).AddSingleton(Studio).BuildServiceProvider();
        var source = new EventSocialCardSource(provider.GetRequiredService<IServiceScopeFactory>());

        Assert.NotNull(await source.FindAsync(EventSocialCardSource.IdOfVenueless(open.SlotId), CancellationToken.None));
        Assert.Null(await source.FindAsync(EventSocialCardSource.IdOfVenueless(secret.SlotId), CancellationToken.None));
        Assert.Null(await source.FindAsync(EventSocialCardSource.IdOfVenueless(Guid.NewGuid()), CancellationToken.None));
    }

    [Fact]
    public async Task TheEventSource_ReadsTheSlotOfThePage_AndRefusesAMalformedId()
    {
        var slotId = Guid.NewGuid();
        var schedule = NSubstitute.Substitute.For<IPublicScheduleClient>();
        schedule.GetSlotDetailAsync("lotos", slotId, Arg.Any<CancellationToken>()).Returns(new PublicSlotLookup(Slot(), false));
        var provider = new ServiceCollection().AddSingleton(schedule).AddSingleton(Studio).BuildServiceProvider();
        var source = new EventSocialCardSource(provider.GetRequiredService<IServiceScopeFactory>());

        var model = await source.FindAsync(EventSocialCardSource.IdOf("lotos", slotId), CancellationToken.None);

        Assert.NotNull(model);
        await schedule.Received(1).GetSlotDetailAsync("lotos", slotId, Arg.Any<CancellationToken>());
        Assert.Null(await source.FindAsync("lotos", CancellationToken.None));
        Assert.Null(await source.FindAsync("lotos~not-a-guid", CancellationToken.None));
        Assert.Null(await source.FindAsync("~" + slotId, CancellationToken.None));
    }

    [Fact]
    public async Task TheSpaceSource_ReadsTheHomeOfTheSlug_NullForAnUnknownOne()
    {
        var homes = Substitute.For<IStudioPublicHomeClient>();
        homes.GetAsync("lotos", Arg.Any<CancellationToken>()).Returns(Home());
        var provider = new ServiceCollection().AddSingleton(homes).BuildServiceProvider();
        var source = new SpaceSocialCardSource(provider.GetRequiredService<IServiceScopeFactory>());

        var model = await source.FindAsync("lotos", CancellationToken.None);

        Assert.Equal("Студія «Лотос»", model!.Title);
        Assert.Null(await source.FindAsync("nobody", CancellationToken.None));
    }

    [Fact]
    public async Task TheInstructorSource_ReadsTheProfileAndTheFaceOfTheSlug_NullForAnUnknownOne()
    {
        var actor = Guid.NewGuid();
        var profile = new PublicPractitionerProfileDto(Guid.NewGuid(), actor, "Олена Коваль", "olena", [new DisciplineDto("Йога", "Yoga", "Wood")], [], null);
        var practitioners = Substitute.For<FlowOS.Web.Practitioner.IPractitionerClient>();
        practitioners.GetPublicProfileBySlugAsync("olena", Arg.Any<CancellationToken>()).Returns(profile);
        var avatars = Substitute.For<FlowOS.Web.Profile.IPersonAvatarClient>();
        avatars.GetAsync(new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(actor), Arg.Any<CancellationToken>()).Returns("face-1");
        var provider = new ServiceCollection().AddSingleton(practitioners).AddSingleton(avatars).BuildServiceProvider();
        var source = new InstructorSocialCardSource(provider.GetRequiredService<IServiceScopeFactory>());

        var model = await source.FindAsync("olena", CancellationToken.None);

        Assert.Equal("face-1", model!.PhotoRef);
        Assert.Null(await source.FindAsync("nobody", CancellationToken.None));
    }
}
