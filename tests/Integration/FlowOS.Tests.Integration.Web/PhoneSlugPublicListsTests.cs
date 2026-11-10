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
/// #9974 against a real database: a profile whose slug is shaped like a phone number (a row written before #6937) is left out of every list a public surface reads — the sitemap's profile list, the search, the
/// by-actor fallback and the discipline rows — while the direct lookup still finds it (its page answers, with noindex). A profile with a normal slug is listed as before.
/// </summary>
[Trait("Category", "RequiresContainer")]
public sealed class PhoneSlugPublicListsTests(ScenarioWorld world) : IClassFixture<ScenarioWorld>
{
    [Fact]
    public async Task APhoneShapedSlug_IsInNoPublicList_ButTheDirectLookupStillFindsIt()
    {
        var tag = Guid.NewGuid().ToString("N")[..8];
        var phone = PlatformActorId.New();
        var normal = PlatformActorId.New();
        var phoneSlug = "380" + string.Concat(Guid.NewGuid().ToByteArray().Take(8).Select(b => (b % 10).ToString()));
        await SeedAsync(tag, phone, phoneSlug);
        await SeedAsync(tag, normal, $"norm-{tag}");
        await using var provider = Provider();
        using var scope = provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<IHiddenActorProjection>().MarkSeededAsync(CancellationToken.None);
        var repository = scope.ServiceProvider.GetRequiredService<IPractitionerProfileRepository>();

        var listed = (await repository.ListPublicProfilesAsync(CancellationToken.None)).Select(p => p.ActorId).ToList();
        var searched = (await repository.SearchAsync(null, null, 0, 100, CancellationToken.None, nameContains: $"Ph{tag}")).Select(p => p.ActorId).ToList();
        var byActors = (await scope.ServiceProvider.GetRequiredService<GetPractitionersByActorIdsHandler>()
            .HandleAsync(new GetPractitionersByActorIdsQuery([phone, normal], PublicOnly: true), CancellationToken.None)).Select(p => p.ActorId).ToList();
        var knownPeople = (await repository.GetByActorIdsAsync([phone, normal], CancellationToken.None)).Select(p => p.ActorId).ToList();
        var byDiscipline = (await repository.GetByDisciplineAsync("Yoga", 0, 500, CancellationToken.None)).Select(p => p.ActorId).ToList();

        Assert.Contains(normal, listed);
        Assert.DoesNotContain(phone, listed);
        Assert.Equal([normal], searched);
        Assert.Equal([normal.Value], byActors);
        Assert.Contains(normal, byDiscipline);
        Assert.DoesNotContain(phone, byDiscipline);
        Assert.NotNull(await repository.FindByActorAsync(phone, CancellationToken.None));
        // Not a public list: the lookup of people a caller already knows (a conversation, a collaboration candidate) still returns the phone-slug profile.
        Assert.Contains(phone, knownPeople);
    }

    private async Task SeedAsync(string tag, PlatformActorId actor, string storedSlug)
    {
        await using var db = new PractitionerDbContext(world.OptionsFor<PractitionerDbContext>());
        var profile = PractitionerProfile.Create(actor, $"Ph{tag} {storedSlug[..3]}");
        profile.SetSlug(PractitionerSlug.FromStored(storedSlug));
        profile.AddDiscipline(new PractitionerDiscipline("Yoga", "Movement", DisciplineElement.Water));
        profile.Activate();
        db.PractitionerProfiles.Add(profile);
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

    private sealed class NoInternalActors : IInternalActorDirectory
    {
        public Task<IReadOnlyCollection<PlatformActorId>> GetInternalActorIdsAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyCollection<PlatformActorId>>([]);
    }
}
