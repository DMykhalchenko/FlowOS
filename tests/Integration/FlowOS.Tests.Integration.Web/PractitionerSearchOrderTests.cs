// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Modules.Practitioner.Application.PlatformAdmin;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Infrastructure;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Modules.Practitioner.Infrastructure.PlatformAdmin;
using FlowOS.Tests.TestKit;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #11449 against a real database: the teachers of /practitioners, of its JSON search and of a discipline's page come in the order of the name the card shows, the id last. They were cut from
/// the order of the id (a Guid) before the page re-sorted, so WHICH teachers a window of 24 held was arbitrary, and the endpoint's pages over that order were arbitrary too.
/// </summary>
[Trait("Category", "RequiresContainer")]
public sealed class PractitionerSearchOrderTests(ScenarioWorld world) : IClassFixture<ScenarioWorld>
{
    [Fact]
    public async Task SearchAndByDiscipline_ReadByName_TheIdBreaksATie_AndPagesOfTheOrderDoNotOverlap()
    {
        var tag = Guid.NewGuid().ToString("N")[..8];
        var names = new[] { "Ярослав", "Олена", "Анна", "Олена", "богдан", "Олена", "Віра", "Олена" };
        var actors = names.Select(_ => PlatformActorId.New()).ToArray();
        await SeedAsync(tag, names, actors);
        await using var provider = Provider();
        using var scope = provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IHiddenActorProjection>().MarkSeededAsync(CancellationToken.None);
        var repository = scope.ServiceProvider.GetRequiredService<IPractitionerProfileRepository>();

        var all = await repository.SearchAsync(null, null, 0, 50, CancellationToken.None, nameContains: $"Ord{tag}");
        var firstPage = await repository.SearchAsync(null, null, 0, 4, CancellationToken.None, nameContains: $"Ord{tag}");
        var secondPage = await repository.SearchAsync(null, null, 4, 4, CancellationToken.None, nameContains: $"Ord{tag}");
        var byDiscipline = (await repository.GetByDisciplineAsync($"Discipline{tag}", 0, 50, CancellationToken.None)).ToList();

        var expectedNames = new[] { "Анна", "богдан", "Віра", "Олена", "Олена", "Олена", "Олена", "Ярослав" };
        Assert.Equal(expectedNames, all.Select(p => p.DisplayName[$"Ord{tag} ".Length..]));
        // Four teachers of one name: the profile id breaks the tie.
        var twins = all.Where(p => p.DisplayName.EndsWith("Олена", StringComparison.Ordinal)).Select(p => p.Id.Value).ToList();
        Assert.Equal(4, twins.Count);
        Assert.Equal(twins.Order(), twins);
        Assert.Equal(all.Select(p => p.Id), [.. firstPage.Select(p => p.Id), .. secondPage.Select(p => p.Id)]);
        Assert.Equal(all.Select(p => p.Id), byDiscipline.Select(p => p.Id));
    }

    // The operator's list of a teacher's OWN disciplines: a discipline keeps no added-at, so the name the operator reads is the only key — added here in the reverse of it.
    [Fact]
    public async Task TheOwnDisciplinesOfATeacher_ReadByName_NotInTheOrderTheyWereAdded()
    {
        var tag = Guid.NewGuid().ToString("N")[..8];
        await using (var seed = new PractitionerDbContext(world.OptionsFor<PractitionerDbContext>()))
        {
            var profile = PractitionerProfile.Create(PlatformActorId.New(), $"Own{tag} Олена");
            profile.SetSlug(PractitionerSlug.From($"own-{tag}"));
            foreach (var name in new[] { "Яблуко", "Бета", "Альфа" })
                profile.AddOwnDiscipline(name, "movement");
            profile.Activate();
            seed.PractitionerProfiles.Add(profile);
            await seed.SaveChangesAsync();
        }

        await using var db = new PractitionerDbContext(world.OptionsFor<PractitionerDbContext>());
        var page = await new PlatformAdminPractitionerRepository(db, new NoInternalActors()).ListAsync($"Own{tag}", 0, 50, CancellationToken.None);

        var item = Assert.Single(page.Items);
        Assert.Equal(["Альфа", "Бета", "Яблуко"], item.OwnDisciplines!.Select(d => d.Name));
    }

    private async Task SeedAsync(string tag, string[] names, PlatformActorId[] actors)
    {
        await using var db = new PractitionerDbContext(world.OptionsFor<PractitionerDbContext>());
        var profiles = new List<PractitionerProfile>();
        for (var i = 0; i < actors.Length; i++)
        {
            var profile = PractitionerProfile.Create(actors[i], $"Ord{tag} {names[i]}");
            profile.SetSlug(PractitionerSlug.From($"ord-{tag}-{i}"));
            profile.AddDiscipline(new PractitionerDiscipline($"Discipline{tag}", "Movement", DisciplineElement.Water));
            profile.Activate();
            profiles.Add(profile);
        }

        // EF sorts the inserts of one SaveChanges by key, so a single batch lands in id order and a missing tie-break would not show. One save per
        // profile, the highest id first, puts the physical order against the id order: only an explicit id key puts the twins right.
        foreach (var profile in profiles.OrderByDescending(p => p.Id.Value))
        {
            db.PractitionerProfiles.Add(profile);
            await db.SaveChangesAsync();
        }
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

    private sealed class NoInternalActors : IInternalActorDirectory
    {
        public Task<IReadOnlyCollection<PlatformActorId>> GetInternalActorIdsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyCollection<PlatformActorId>>([]);
    }
}
