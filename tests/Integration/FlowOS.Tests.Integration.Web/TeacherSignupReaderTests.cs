using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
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

/// <summary>#11814 against a real database: the teachers who signed up since a date, with the page ready only for an active profile whose slug is not a phone number; the platform's own accounts are left out.</summary>
[Trait("Category", "RequiresContainer")]
public sealed class TeacherSignupReaderTests(ScenarioWorld world) : IClassFixture<ScenarioWorld>
{
    [Fact]
    public async Task ReadsSignupsSinceTheDate_WithThePageReadyOnlyForARealActiveProfile_AndNotTheInternalAccounts()
    {
        var tag = Guid.NewGuid().ToString("N")[..8];
        var ready = PlatformActorId.New();
        var draft = PlatformActorId.New();
        var phone = PlatformActorId.New();
        var service = PlatformActorId.New();
        await SeedAsync($"Rd{tag}", ready, $"ready-{tag}", activate: true);
        await SeedAsync($"Dr{tag}", draft, $"draft-{tag}", activate: false);
        await SeedAsync($"Ph{tag}", phone, "380" + string.Concat(Guid.NewGuid().ToByteArray().Take(8).Select(b => (b % 10).ToString())), activate: true);
        await SeedAsync($"Sv{tag}", service, $"service-{tag}", activate: true);
        await using var provider = Provider(service);
        using var scope = provider.CreateScope();

        var reader = scope.ServiceProvider.GetRequiredService<ITeacherSignupReader>();
        var since = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var read = (await reader.ListSignedUpSinceAsync(since, CancellationToken.None)).ToDictionary(t => t.ActorId);
        var future = await reader.ListSignedUpSinceAsync(new DateTimeOffset(2100, 1, 1, 0, 0, 0, TimeSpan.Zero), CancellationToken.None);

        Assert.True(read[ready].PageReady);
        Assert.False(read[draft].PageReady);
        Assert.False(read[phone].PageReady);
        Assert.DoesNotContain(service, read.Keys);
        Assert.DoesNotContain(future, t => t.ActorId == ready);
    }

    private async Task SeedAsync(string name, PlatformActorId actor, string slug, bool activate)
    {
        await using var db = new PractitionerDbContext(world.OptionsFor<PractitionerDbContext>());
        var profile = PractitionerProfile.Create(actor, name);
        profile.SetSlug(PractitionerSlug.FromStored(slug));
        profile.AddDiscipline(new PractitionerDiscipline("Yoga", "Movement", DisciplineElement.Water));
        if (activate)
            profile.Activate();
        db.PractitionerProfiles.Add(profile);
        await db.SaveChangesAsync();
    }

    private ServiceProvider Provider(PlatformActorId internalActor)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Platform"] = world.ConnectionString })
            .Build();
        var services = new ServiceCollection();
        services.AddSingleton<IInternalActorDirectory>(new InternalActors([internalActor]));
        services.AddPractitionerInfrastructure(configuration);
        return services.BuildServiceProvider();
    }

    private sealed class InternalActors(IReadOnlyCollection<PlatformActorId> ids) : IInternalActorDirectory
    {
        public Task<IReadOnlyCollection<PlatformActorId>> GetInternalActorIdsAsync(CancellationToken cancellationToken) => Task.FromResult(ids);
    }
}
