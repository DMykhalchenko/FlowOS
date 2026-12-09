using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Modules.Practitioner.Infrastructure.PlatformAdmin;
using FlowOS.Tests.TestKit;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// The operator's practitioner directory query against a real database (#5980). Npgsql cannot translate a
/// predicate over the converter-mapped <c>Slug</c> (the sitemap's 500, #3658), and only a real provider says
/// whether the projection this repository relies on actually runs.
/// </summary>
[Trait("Category", "RequiresContainer")]
public sealed class PlatformAdminPractitionerRepositoryTests(ScenarioWorld world) : IClassFixture<ScenarioWorld>
{
    [Fact]
    public async Task List_ReturnsEveryStatus_IncludingInternalAccounts_ActiveFirst()
    {
        var internalActor = PlatformActorId.New();
        var seed = await SeedAsync(internalActor);

        var page = await Repository(internalActor).ListAsync(null, 0, 50, CancellationToken.None);

        var ours = page.Items.Where(i => seed.Contains(i.Slug)).ToList();
        Assert.Equal(4, ours.Count);
        Assert.Equal(PractitionerStatus.Active, ours[0].Status);
        Assert.Equal(PractitionerStatus.Deleted, ours[^1].Status);
        Assert.Contains(ours, i => i.Slug == seed.InternalSlug && i.IsInternal);
        Assert.Contains(ours, i => i.Status == PractitionerStatus.Draft && !i.IsInternal);
        Assert.True(page.CountsByStatus[PractitionerStatus.Deleted] >= 1);
    }

    [Fact]
    public async Task List_MatchesANameFragment_OrAnAddressFragment_CaseInsensitively()
    {
        var actor = PlatformActorId.New();
        var seed = await SeedAsync(actor);

        var byName = await Repository(actor).ListAsync(seed.NameMarker.ToUpperInvariant(), 0, 50, CancellationToken.None);
        var byAddress = await Repository(actor).ListAsync(seed.SlugMarker.ToUpperInvariant(), 0, 50, CancellationToken.None);

        Assert.Equal(4, byName.TotalMatches);
        Assert.Equal(4, byAddress.TotalMatches);
        Assert.Equal(0, (await Repository(actor).ListAsync("no-such-" + Guid.NewGuid().ToString("N"), 0, 50, CancellationToken.None)).TotalMatches);
    }

    [Fact]
    public async Task List_PagesByTheWindow_AndKeepsTheTotal()
    {
        var actor = PlatformActorId.New();
        var seed = await SeedAsync(actor);

        var first = await Repository(actor).ListAsync(seed.SlugMarker, 0, 3, CancellationToken.None);
        var second = await Repository(actor).ListAsync(seed.SlugMarker, 3, 3, CancellationToken.None);

        Assert.Equal(3, first.Items.Count);
        Assert.Single(second.Items);
        Assert.Equal(4, first.TotalMatches);
        Assert.DoesNotContain(second.Items, s => first.Items.Any(f => f.Id == s.Id));
    }

    private PlatformAdminPractitionerRepository Repository(PlatformActorId internalActor)
    {
        return new PlatformAdminPractitionerRepository(
            new PractitionerDbContext(world.OptionsFor<PractitionerDbContext>()), new FixedInternalActors(internalActor));
    }

    private async Task<Seeded> SeedAsync(PlatformActorId internalActor)
    {
        var tag = Guid.NewGuid().ToString("N")[..8];
        var name = "Dir" + tag;
        var slug = "dir-" + tag;
        var internalSlug = $"{slug}-service";

        await using var db = new PractitionerDbContext(world.OptionsFor<PractitionerDbContext>());
        db.PractitionerProfiles.Add(Profile(PlatformActorId.New(), $"{name} Active", $"{slug}-active", activate: true));
        db.PractitionerProfiles.Add(Profile(PlatformActorId.New(), $"{name} Draft", $"{slug}-draft", activate: false));
        db.PractitionerProfiles.Add(Profile(internalActor, $"{name} Service", internalSlug, activate: true));
        var deleted = Profile(PlatformActorId.New(), $"{name} Deleted", $"{slug}-deleted", activate: true);
        deleted.Delete();
        db.PractitionerProfiles.Add(deleted);
        await db.SaveChangesAsync();

        return new Seeded(name, slug, internalSlug);
    }

    private static PractitionerProfile Profile(PlatformActorId actor, string name, string slug, bool activate)
    {
        var profile = PractitionerProfile.Create(actor, name);
        profile.SetSlug(PractitionerSlug.From(slug));
        if (activate)
        {
            profile.AddDiscipline(new PractitionerDiscipline("Yoga", "Movement", DisciplineElement.Water));
            profile.Activate();
        }

        return profile;
    }

    private sealed class FixedInternalActors(PlatformActorId actor) : IInternalActorDirectory
    {
        public Task<IReadOnlyCollection<PlatformActorId>> GetInternalActorIdsAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyCollection<PlatformActorId>>([actor]);
    }

    private sealed record Seeded(string NameMarker, string SlugMarker, string InternalSlug)
    {
        public bool Contains(string slug) => slug.StartsWith(SlugMarker, StringComparison.Ordinal);
    }
}
