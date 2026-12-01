using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #3229 — the disciplines gate must not strand an account that reached it without a StudentProfile.
// SetStudentDisciplinePreferences throws student.profile_not_found on a missing profile, so the Web client
// provisions one first (idempotently). These pin that behaviour on the real StudentClient, since every
// component test replaces it with a stub and so exercises none of this wiring.
public sealed class StudentClientProvisioningTests
{
    [Fact]
    public async Task SetDisciplinePreferences_WhenNoProfileExists_ProvisionsItAndSucceeds()
    {
        var repo = new InMemoryStudentProfileRepository();
        var client = BuildClient(repo);
        var actor = PlatformActorId.New();

        var dto = await client.SetDisciplinePreferencesAsync(actor, "Alice", ["Hatha"], CancellationToken.None);

        Assert.Equal(["Hatha"], dto.DisciplinePreferences);
        Assert.NotNull(await repo.FindByActorAsync(actor, CancellationToken.None));
    }

    [Fact]
    public async Task SetDisciplinePreferences_WhenProfileAlreadyExists_DoesNotProvisionASecond()
    {
        var repo = new InMemoryStudentProfileRepository();
        var actor = PlatformActorId.New();
        await repo.AddAsync(StudentProfile.Provision(actor, "Alice"), CancellationToken.None);
        var client = BuildClient(repo);

        var dto = await client.SetDisciplinePreferencesAsync(actor, "Alice", ["Vinyasa"], CancellationToken.None);

        Assert.Equal(["Vinyasa"], dto.DisciplinePreferences);
        Assert.Equal(1, repo.Count);
    }

    // #3455 — the client resolves its handlers per operation from a child scope instead of taking them
    // in its constructor, so the test builds the container it resolves them from. The repository is a
    // singleton on purpose: it stands in for the shared store, and registering it per-scope would make
    // the provisioning write invisible to the preferences read that follows it.
    private static StudentClient BuildClient(IStudentProfileRepository repo)
    {
        var services = new ServiceCollection();
        services.AddSingleton(repo);
        services.AddScoped<GetStudentProfileHandler>();
        services.AddScoped<ActivateStudentFacetHandler>();
        services.AddScoped<SetStudentDisciplinePreferencesHandler>();
        services.AddScoped<SetStudentLocationHandler>();
        // Not exercised by SetDisciplinePreferencesAsync — stubbed so the scope can resolve them.
        services.AddSingleton(Substitute.For<IEdgeRepository>());
        services.AddSingleton(Substitute.For<IStudioInstructorRepository>());
        services.AddSingleton(Substitute.For<IScheduleSlotRepository>());
        services.AddSingleton(Substitute.For<ITenantRepository>());
        services.AddScoped<GetFollowedActorsHandler>();
        services.AddScoped<GetStudentFeedHandler>();

        return new StudentClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    private sealed class InMemoryStudentProfileRepository : IStudentProfileRepository
    {
        private readonly Dictionary<StudentProfileId, StudentProfile> _store = [];
        public int Count => _store.Count;

        public Task<StudentProfile?> FindAsync(StudentProfileId id, CancellationToken ct)
        {
            _store.TryGetValue(id, out var profile);
            return Task.FromResult(profile);
        }

        public Task<StudentProfile?> FindByActorAsync(PlatformActorId actorId, CancellationToken ct)
            => Task.FromResult(_store.Values.FirstOrDefault(p => p.ActorId == actorId));

        public Task<IReadOnlyList<StudentProfile>> GetContactOfferCandidatesAsync(int batchSize, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<StudentProfile>>([]);

        public Task<IReadOnlyList<StudentProfile>> GetContactOffersDueAsync(DateTimeOffset now, int batchSize, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<StudentProfile>>([]);

        public Task AddAsync(StudentProfile profile, CancellationToken ct)
        {
            _store[profile.Id] = profile;
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }
}
