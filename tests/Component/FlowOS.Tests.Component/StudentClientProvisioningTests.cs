using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Student;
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

    private static StudentClient BuildClient(IStudentProfileRepository repo)
        => new(
            new GetStudentProfileHandler(repo),
            new ActivateStudentFacetHandler(repo),
            new SetStudentDisciplinePreferencesHandler(repo),
            new SetStudentLocationHandler(repo),
            // Not exercised by SetDisciplinePreferencesAsync — stubbed so the client can be constructed.
            new GetFollowedActorsHandler(Substitute.For<IEdgeRepository>()),
            new GetStudentFeedHandler(Substitute.For<IStudioInstructorRepository>(), Substitute.For<IScheduleSlotRepository>()),
            Substitute.For<ITenantRepository>());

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

        public Task AddAsync(StudentProfile profile, CancellationToken ct)
        {
            _store[profile.Id] = profile;
            return Task.CompletedTask;
        }

        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }
}
