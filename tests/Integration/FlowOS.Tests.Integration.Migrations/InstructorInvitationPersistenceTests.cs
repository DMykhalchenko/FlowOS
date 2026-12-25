using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.Invitations;
using FlowOS.Modules.Practitioner.Infrastructure;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Migrations;

// #7437 — the invitation of an instructor by phone, against a real PostgreSQL: the migration creates the
// table, the handlers (through the real repositories) persist an accept as ONE commit (invitation spent,
// profile created, collaboration opened carrying the placeholder), and the row version (xmin) makes a
// second concurrent accept lose instead of opening a second collaboration.
[Trait("Category", "RequiresContainer")]
[Collection(MigrationsPostgresCollection.Name)]
public sealed class InstructorInvitationPersistenceTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly Guid Target = Guid.NewGuid();
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"flowos_instructor_invitation_test_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var scope = BuildProvider().CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<PractitionerDbContext>().Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private ServiceProvider BuildProvider()
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["ConnectionStrings:Platform"] = _connectionString })
            .Build();
        var services = new ServiceCollection();
        services.AddPractitionerInfrastructure(configuration);
        services.AddSingleton<IInstructorInvitationDelivery>(new NoSmsKey());
        services.AddSingleton<IInternalActorDirectory>(new NoInternalActors());
        return services.BuildServiceProvider();
    }

    private sealed class NoInternalActors : IInternalActorDirectory
    {
        public Task<IReadOnlyCollection<PlatformActorId>> GetInternalActorIdsAsync(CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyCollection<PlatformActorId>>([]);
    }

    private sealed class NoSmsKey : IInstructorInvitationDelivery
    {
        public Task<InstructorInvitationDeliveryOutcome> SendAsync(
            string phone, string inviteeName, string link, CancellationToken cancellationToken)
            => Task.FromResult(InstructorInvitationDeliveryOutcome.SmsNotConfigured);
    }

    private async Task<InstructorInvitationIssued> InviteAsync(ServiceProvider provider)
    {
        await using var scope = provider.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<InviteInstructorByPhoneHandler>().HandleAsync(
            new InviteInstructorByPhoneCommand(Tenant, Target, "Olena", "0671234567", "https://flowos.test/invite/"),
            CancellationToken.None);
    }

    [Fact]
    public async Task InviteWithoutSmsKey_PersistsTheInvitationAndReturnsTheTypedErrorWithALiveLink()
    {
        await using var provider = BuildProvider();

        var issued = await InviteAsync(provider);

        Assert.Equal("practitioner.instructor_invitation_sms_unavailable", issued.ErrorCode);
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PractitionerDbContext>();
        var stored = await db.InstructorInvitations.SingleAsync(i => i.Token == new InstructorInvitationToken(issued.Token));
        Assert.Equal("+380671234567", stored.Phone);
        Assert.Equal(InstructorInvitationStatus.Pending, stored.Status);
    }

    [Fact]
    public async Task Repeat_ReplacesTheTokenOnTheSameRow()
    {
        await using var provider = BuildProvider();
        var first = await InviteAsync(provider);

        var second = await InviteAsync(provider);

        Assert.NotEqual(first.Token, second.Token);
        await using var scope = provider.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PractitionerDbContext>();
        Assert.Equal(1, await db.InstructorInvitations.CountAsync(i => i.TargetStudioInstructorId == Target));
        Assert.False(await db.InstructorInvitations.AnyAsync(i => i.Token == new InstructorInvitationToken(first.Token)));
    }

    [Fact]
    public async Task Accept_PersistsTheProfileAndTheActiveCollaborationInOneCommit_AndASecondAcceptLoses()
    {
        await using var provider = BuildProvider();
        var issued = await InviteAsync(provider);
        var actor = PlatformActorId.New();

        await using (var scope = provider.CreateAsyncScope())
        {
            var accepted = await scope.ServiceProvider.GetRequiredService<AcceptInstructorInvitationHandler>()
                .HandleAsync(new AcceptInstructorInvitationCommand(issued.Token, actor), CancellationToken.None);
            Assert.Equal(Target, accepted.TargetStudioInstructorId);
        }

        await using (var scope = provider.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<PractitionerDbContext>();
            Assert.Equal(InstructorInvitationStatus.Accepted,
                (await db.InstructorInvitations.SingleAsync(i => i.TargetStudioInstructorId == Target)).Status);
            Assert.True(await db.PractitionerProfiles.AnyAsync(p => p.ActorId == actor));
            var collaboration = await db.StudioCollaborations.SingleAsync(c => c.PractitionerActorId == actor);
            Assert.Equal(CollaborationStatus.Active, collaboration.Status);
            Assert.Equal(Target, collaboration.TargetStudioInstructorId);
        }

        await using var again = provider.CreateAsyncScope();
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            again.ServiceProvider.GetRequiredService<AcceptInstructorInvitationHandler>()
                .HandleAsync(new AcceptInstructorInvitationCommand(issued.Token, PlatformActorId.New()), CancellationToken.None));
        Assert.Equal("practitioner.instructor_invitation_already_accepted", ex.Message);
    }

    [Fact]
    public async Task TwoConcurrentAccepts_OfOneLink_OnlyOneWins()
    {
        await using var provider = BuildProvider();
        var issued = await InviteAsync(provider);

        await using var a = provider.CreateAsyncScope();
        await using var b = provider.CreateAsyncScope();
        var dbA = a.ServiceProvider.GetRequiredService<PractitionerDbContext>();
        var dbB = b.ServiceProvider.GetRequiredService<PractitionerDbContext>();
        var token = new InstructorInvitationToken(issued.Token);
        var invA = await dbA.InstructorInvitations.SingleAsync(i => i.Token == token);
        var invB = await dbB.InstructorInvitations.SingleAsync(i => i.Token == token);

        invA.Accept(PlatformActorId.New(), TimeProvider.System.GetUtcNow());
        invB.Accept(PlatformActorId.New(), TimeProvider.System.GetUtcNow());
        await dbA.SaveChangesAsync();

        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => dbB.SaveChangesAsync());
    }
}
