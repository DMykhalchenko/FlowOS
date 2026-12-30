// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12156 layer 6 (boards SpaceSeekPublic, DeskSpaceSeekPublic): the public «Простори шукають викладачів» — what the read exposes (a space by name and place, the terms, never a person), whose spaces it leaves out, and the page's states.
public sealed class PublicTeacherSeekTests : FlowOSTestContext
{
    private static readonly DateTimeOffset Now = new(2027, 1, 10, 9, 0, 0, TimeSpan.Zero);

    private static readonly ICityReference Cities = JsonCityReference.FromJson(
        """{ "version": "v1", "cities": [ { "slug": "kyiv", "nameUk": "Київ", "locativeUk": "у Києві", "aliases": [] }, { "slug": "lviv", "nameUk": "Львів", "locativeUk": "у Львові", "aliases": [] } ] }""");

    private sealed class SeekClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private static TeacherSeekRequest Request(TenantId space, string discipline = "Vinyasa", SessionFormat format = SessionFormat.Group) =>
        TeacherSeekRequest.Publish(
            space, PlatformActorId.New(), discipline, new SeekWhen(SeekDays.Wednesday | SeekDays.Saturday, PartsOfDay.Evening, null), format,
            TeacherSeekArrangement.Discuss, null, Now.AddDays(-1));

    private static ServiceProvider Provider(bool flagOn, IReadOnlyList<TeacherSeekRequest> open, Dictionary<TenantId, Tenant> tenants, params TenantId[] withheldSpaces)
    {
        var repository = Substitute.For<ITeacherSeekRepository>();
        repository.GetOpenAtAsync(Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>()).Returns(open);
        var tenantRepository = Substitute.For<ITenantRepository>();
        tenantRepository.FindAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(call => tenants.GetValueOrDefault(call.Arg<TenantId>()));
        var withheld = Substitute.For<IWithheldTenants>();
        withheld.IsWithheldAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(call => withheldSpaces.Contains(call.Arg<TenantId>()));

        return new ServiceCollection()
            .AddSingleton<IReleaseFlagGate>(flagOn ? new OnlyReleaseFlagGate(ReleaseFlags.RelationshipsSeekTeacher) : new OffReleaseFlagGate())
            .AddSingleton(repository)
            .AddSingleton(Cities)
            .AddSingleton(tenantRepository)
            .AddSingleton(withheld)
            .AddSingleton(Substitute.For<IStudioCollaborationRepository>())
            .AddSingleton(Substitute.For<IPractitionerHiddenActors>())
            .AddScoped<TeacherSeekReach>()
            .BuildServiceProvider();
    }

    private static PublicTeacherSeekClient Client(ServiceProvider provider) => new(provider.GetRequiredService<IServiceScopeFactory>(), new SeekClock(Now));

    private static Tenant Space(string name, string? locality)
    {
        var tenant = Tenant.Create(TenantId.New(), name, $"{name.ToLowerInvariant()}-{Guid.NewGuid():N}"[..20]);
        return tenant;
    }

    [Fact]
    public async Task TheRead_ListsOpenRequestsWithTheSpacesName_AndLeavesOutAWithheldOrUnknownSpace()
    {
        var shown = Space("Простір Дихання", null);
        shown.SetLogo("logo.abc");
        var withheld = Space("Прихований", null);
        var unknown = TenantId.New();
        using var provider = Provider(true, [Request(shown.Id), Request(withheld.Id), Request(unknown)],
            new() { [shown.Id] = shown, [withheld.Id] = withheld }, withheld.Id);

        var cards = await Client(provider).GetAsync(CancellationToken.None);

        var card = Assert.Single(cards);
        Assert.Equal("Простір Дихання", card.SpaceName);
        Assert.Equal("logo.abc", card.LogoRef);
        Assert.Equal("Vinyasa", card.Discipline);
        Assert.Equal(SessionFormat.Group, card.Format);
        Assert.Equal(TeacherSeekArrangement.Discuss, card.Arrangement);
    }

    [Fact]
    public async Task TheRead_IsEmpty_WhileTheFlagIsOff()
    {
        var space = Space("Простір Дихання", null);
        using var provider = Provider(false, [Request(space.Id)], new() { [space.Id] = space });

        Assert.Empty(await Client(provider).GetAsync(CancellationToken.None));
    }

    [Fact]
    public void ThePage_DrawsACardPerRequest_FiltersByDiscipline_AndAGuestsKeyLeadsToActivation()
    {
        this.AddAuthorization();
        var taxonomy = Substitute.For<IDisciplineTaxonomyReader>();
        taxonomy.GetAll().Returns([]);
        Services.AddSingleton(taxonomy);
        Services.AddSingleton(Cities);
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.RelationshipsSeekTeacher));
        Services.AddSingleton<IPublicTeacherSeekClient>(new FakeSeeks(
            Card("Простір Дихання", "Звукотерапія") with { LogoRef = "logo.abc" }, Card("Синтез", "Пілатес")));

        var all = Render<SpaceSeekPublicPage>();
        Assert.Equal(2, all.FindAll("[data-testid=space-seek-card]").Count);
        Assert.StartsWith("/media/logo.abc", all.FindAll(".sks-avatar")[0].QuerySelector("img")!.GetAttribute("src"), StringComparison.Ordinal);
        Assert.Equal("С", all.FindAll(".sks-avatar")[1].TextContent);
        Assert.Equal("/activate", all.FindAll("[data-testid=space-seek-respond]")[0].GetAttribute("href"));

        var nav = Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>();
        nav.NavigateTo(Microsoft.AspNetCore.WebUtilities.QueryHelpers.AddQueryString(nav.Uri, "d", "Пілатес"));
        var filtered = Render<SpaceSeekPublicPage>();
        Assert.Single(filtered.FindAll("[data-testid=space-seek-card]"));
        Assert.Contains("Синтез", filtered.Find("[data-testid=space-seek-card]").TextContent);
    }

    [Fact]
    public void ThePage_WithNoRequest_SaysSo_AndStillOffersToStartTeaching()
    {
        this.AddAuthorization();
        var taxonomy = Substitute.For<IDisciplineTaxonomyReader>();
        taxonomy.GetAll().Returns([]);
        Services.AddSingleton(taxonomy);
        Services.AddSingleton(Cities);
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.RelationshipsSeekTeacher));
        Services.AddSingleton<IPublicTeacherSeekClient>(new FakeSeeks());

        var cut = Render<SpaceSeekPublicPage>();

        Assert.Single(cut.FindAll("[data-testid=space-seek-empty]"));
        Assert.Equal("/activate", cut.Find(".sks-key").GetAttribute("href"));
    }

    private static PublicTeacherSeekCard Card(string space, string discipline) => new(
        Guid.NewGuid(), space, null, null, discipline, SessionFormat.Group, new SeekWhen(SeekDays.Wednesday, PartsOfDay.Evening, null), TeacherSeekArrangement.InSchedule, Now);

    private sealed class FakeSeeks(params PublicTeacherSeekCard[] cards) : IPublicTeacherSeekClient
    {
        public Task<IReadOnlyList<PublicTeacherSeekCard>> GetAsync(CancellationToken cancellationToken) => Task.FromResult<IReadOnlyList<PublicTeacherSeekCard>>(cards);
    }
}
