using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Infrastructure;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #9975, DEC-139 against a real database: the lists the sitemap, /practitioners and its search read leave out a hidden actor, a cleared one returns unchanged, an older redelivered event does not hide them again,
/// and a projection that was never seeded shows NOBODY. The direct lookup (the /p link) is never filtered. One sequence in one test, because «seeded» is one row for the whole database.
/// </summary>
[Trait("Category", "RequiresContainer")]
public sealed class HiddenActorPublicListsTests(ScenarioWorld world) : IClassFixture<ScenarioWorld>
{
    [Fact]
    public async Task ListsFollowTheProjection_AndFailClosedUntilItIsSeeded()
    {
        var tag = Guid.NewGuid().ToString("N")[..8];
        var shown = PlatformActorId.New();
        var hidden = PlatformActorId.New();
        await SeedProfilesAsync(tag, shown, hidden);
        await using var provider = Provider();

        // Not seeded: every public list is empty — fail closed — while the direct lookup still answers.
        using (var scope = provider.CreateScope())
        {
            Assert.Empty(await Ours(scope, tag, p => p.ListPublicProfilesAsync(CancellationToken.None)));
            Assert.Empty(await SearchAsync(scope, tag));
            Assert.Empty(await PublicByActorsAsync(scope, shown, hidden));
            // The plain lookup of people the caller already knows (conversations, collaboration candidates) is not a public list: it answers while the projection is not seeded.
            Assert.Equal(2, (await scope.ServiceProvider.GetRequiredService<IPractitionerProfileRepository>().GetByActorIdsAsync([shown, hidden], CancellationToken.None)).Count);
            Assert.NotNull(await scope.ServiceProvider.GetRequiredService<IPractitionerProfileRepository>().FindByActorAsync(hidden, CancellationToken.None));
            Assert.False((await scope.ServiceProvider.GetRequiredService<IPractitionerHiddenActors>().GetAsync(HidingLevels.Catalogue, CancellationToken.None)).Ready);
        }

        await Apply(provider, hidden, HidingLevels.Catalogue, 1);
        await Seed(provider);

        // Seeded: the hidden actor is gone from every list, the other is there, the direct lookup still works.
        using (var scope = provider.CreateScope())
        {
            Assert.Equal([shown], await ActorsOf(scope, tag));
            Assert.Equal([shown], (await SearchAsync(scope, tag)).Select(p => p.ActorId));
            Assert.Equal([shown.Value], (await PublicByActorsAsync(scope, shown, hidden)).Select(p => p.ActorId));
            Assert.Equal(2, (await scope.ServiceProvider.GetRequiredService<IPractitionerProfileRepository>().GetByActorIdsAsync([shown, hidden], CancellationToken.None)).Count);
            Assert.NotNull(await scope.ServiceProvider.GetRequiredService<IPractitionerProfileRepository>().FindByActorAsync(hidden, CancellationToken.None));
        }

        // Cleared: both are listed again, exactly as before.
        await Apply(provider, hidden, HidingLevels.None, 2);
        using (var scope = provider.CreateScope())
            Assert.Equivalent(new[] { shown, hidden }, await ActorsOf(scope, tag));

        // An older event redelivered after the clear does not hide them again.
        await Apply(provider, hidden, HidingLevels.Catalogue, 1);
        using (var scope = provider.CreateScope())
            Assert.Equivalent(new[] { shown, hidden }, await ActorsOf(scope, tag));

        // An account lock also hides from the catalogue lists.
        await Apply(provider, hidden, HidingLevels.Everywhere, 3);
        using (var scope = provider.CreateScope())
            Assert.Equal([shown], await ActorsOf(scope, tag));
    }

    private async Task SeedProfilesAsync(string tag, params PlatformActorId[] actors)
    {
        await using var db = new PractitionerDbContext(world.OptionsFor<PractitionerDbContext>());
        for (var i = 0; i < actors.Length; i++)
        {
            var profile = PractitionerProfile.Create(actors[i], $"Hid{tag} {i}");
            profile.SetSlug(PractitionerSlug.From($"hid-{tag}-{i}"));
            profile.AddDiscipline(new PractitionerDiscipline("Yoga", "Movement", DisciplineElement.Water));
            profile.Activate();
            db.PractitionerProfiles.Add(profile);
        }

        await db.SaveChangesAsync();
    }

    private ServiceProvider Provider()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Platform"] = world.ConnectionString })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<IInternalActorDirectory, NoInternalActors>();
        services.AddPractitionerInfrastructure(configuration);
        return services.BuildServiceProvider();
    }

    private static async Task Apply(ServiceProvider provider, PlatformActorId actor, int level, long version)
    {
        using var scope = provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ApplySubjectHidingChangedHandler>()
            .HandleAsync(new ApplySubjectHidingChangedCommand(actor, level, version), CancellationToken.None);
    }

    private static async Task Seed(ServiceProvider provider)
    {
        using var scope = provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IHiddenActorProjection>().MarkSeededAsync(CancellationToken.None);
    }

    private static async Task<IReadOnlyList<PlatformActorId>> ActorsOf(IServiceScope scope, string tag) =>
        [.. (await Ours(scope, tag, p => p.ListPublicProfilesAsync(CancellationToken.None))).Select(r => r.ActorId)];

    private static async Task<IReadOnlyList<PublicPractitionerRef>> Ours(
        IServiceScope scope, string tag, Func<IPractitionerProfileRepository, Task<IReadOnlyList<PublicPractitionerRef>>> read) =>
        [.. (await read(scope.ServiceProvider.GetRequiredService<IPractitionerProfileRepository>())).Where(r => r.Slug.StartsWith($"hid-{tag}-", StringComparison.Ordinal))];

    private static async Task<IReadOnlyList<PractitionerProfileDto>> PublicByActorsAsync(IServiceScope scope, params PlatformActorId[] actors) =>
        await scope.ServiceProvider.GetRequiredService<GetPractitionersByActorIdsHandler>()
            .HandleAsync(new GetPractitionersByActorIdsQuery(actors, PublicOnly: true), CancellationToken.None);

    private static async Task<IReadOnlyList<PractitionerProfile>> SearchAsync(IServiceScope scope, string tag) =>
        await scope.ServiceProvider.GetRequiredService<IPractitionerProfileRepository>()
            .SearchAsync(null, null, 0, 50, CancellationToken.None, nameContains: $"Hid{tag}");

    private sealed class NoInternalActors : IInternalActorDirectory
    {
        public Task<IReadOnlyCollection<PlatformActorId>> GetInternalActorIdsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyCollection<PlatformActorId>>([]);
    }
}
