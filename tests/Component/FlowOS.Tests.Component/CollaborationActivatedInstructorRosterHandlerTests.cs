// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #4377 — DEC-031/DEC-032: accepting a StudioCollaboration never created/linked the StudioInstructor
// roster row it consented to, so an accepted teacher was never selectable on the host's create-class
// form. CollaborationActivated had zero subscribers before this handler.
public sealed class CollaborationActivatedInstructorRosterHandlerTests
{
    private static readonly TenantId Tenant = TenantId.New();

    [Fact]
    public async Task HandleAsync_CreatesAndLinksAnInstructorRow_NamedAfterThePractitionersProfile()
    {
        var actor = PlatformActorId.New();
        var roster = new FakeStudioInstructorRepository();
        var (handler, provider) = Build(roster, actor, "Маргарита Михальченко");
        using var _ = provider;

        await handler.HandleAsync(Message(actor), CancellationToken.None);

        var created = Assert.Single(roster.All);
        Assert.Equal("Маргарита Михальченко", created.DisplayName);
        Assert.Equal(actor, created.LinkedActorId);
        Assert.Equal(Tenant, created.TenantId);
    }

    [Fact]
    public async Task HandleAsync_Redelivered_DoesNotCreateASecondRosterRow()
    {
        var actor = PlatformActorId.New();
        var roster = new FakeStudioInstructorRepository();
        var (handler, provider) = Build(roster, actor, "Маргарита Михальченко");
        using var _ = provider;

        await handler.HandleAsync(Message(actor), CancellationToken.None);
        await handler.HandleAsync(Message(actor), CancellationToken.None);

        Assert.Single(roster.All);
    }

    [Fact]
    public async Task HandleAsync_ActorAlreadyLinkedInThisTenant_DoesNothing()
    {
        // The idempotency check must be TENANT-scoped: a practitioner already collaborating with one
        // studio must still get their own roster row when a SECOND studio's collaboration activates.
        var actor = PlatformActorId.New();
        var roster = new FakeStudioInstructorRepository();
        var existing = StudioInstructor.Create(Tenant, "Already Here");
        existing.LinkActor(actor);
        roster.All.Add(existing);
        var (handler, provider) = Build(roster, actor, "Маргарита Михальченко");
        using var _ = provider;

        await handler.HandleAsync(Message(actor), CancellationToken.None);

        Assert.Single(roster.All);
    }

    [Fact]
    public async Task HandleAsync_SuspendedOrDraftProfile_StillCreatesTheRosterRow()
    {
        // Consent already happened at Accept() — a profile that isn't Active by the time the outbox
        // drains must still get its roster row, not be silently and permanently skipped.
        var actor = PlatformActorId.New();
        var roster = new FakeStudioInstructorRepository();
        var (handler, provider) = Build(roster, actor, "Маргарита Михальченко", activate: false);
        using var _ = provider;

        await handler.HandleAsync(Message(actor), CancellationToken.None);

        Assert.Single(roster.All);
    }

    [Fact]
    public async Task HandleAsync_DisplayNameLongerThan120Chars_IsTruncatedRatherThanThrowing()
    {
        // PractitionerProfile.DisplayName has no domain cap (only a 200-char DB column limit);
        // StudioInstructor.Create throws over 120. A legal 121-200 char name must not poison the
        // message and get the outbox drainer to abandon it after MaxAttempts.
        var actor = PlatformActorId.New();
        var longName = new string('М', 150);
        var roster = new FakeStudioInstructorRepository();
        var (handler, provider) = Build(roster, actor, longName);
        using var _ = provider;

        await handler.HandleAsync(Message(actor), CancellationToken.None);

        var created = Assert.Single(roster.All);
        Assert.Equal(120, created.DisplayName.Length);
    }

    [Fact]
    public async Task HandleAsync_NoProfileForTheActor_CreatesNoRosterRow()
    {
        // A defensive fail-closed path: this should not happen (a real CollaborationActivated always
        // names a real profile), but a background consumer must not create a nameless/garbage row.
        var actor = PlatformActorId.New();
        var roster = new FakeStudioInstructorRepository();
        var (handler, provider) = Build(roster, actor, displayName: null);
        using var _ = provider;

        await handler.HandleAsync(Message(actor), CancellationToken.None);

        Assert.Empty(roster.All);
    }

    // #4456 — a host designated an existing, unlinked placeholder at invite time: the handler must link
    // THAT row (no new row) instead of running its usual create-a-new-row path.
    [Fact]
    public async Task HandleAsync_WithDesignatedUnlinkedPlaceholder_LinksThatRow_InsteadOfCreatingANewOne()
    {
        var actor = PlatformActorId.New();
        var roster = new FakeStudioInstructorRepository();
        var placeholder = StudioInstructor.Create(Tenant, "Placeholder Instructor");
        roster.All.Add(placeholder);
        var (handler, provider) = Build(roster, actor, "Маргарита Михальченко");
        using var _ = provider;

        await handler.HandleAsync(Message(actor, placeholder.Id.Value), CancellationToken.None);

        var row = Assert.Single(roster.All);
        Assert.Same(placeholder, row);
        Assert.Equal(actor, row.LinkedActorId);
        Assert.Equal("Placeholder Instructor", row.DisplayName); // linking never renames the placeholder
    }

    [Fact]
    public async Task HandleAsync_WithDesignatedPlaceholder_ThatNoLongerExists_FallsBackToCreatingANewRow()
    {
        var actor = PlatformActorId.New();
        var roster = new FakeStudioInstructorRepository();
        var (handler, provider) = Build(roster, actor, "Маргарита Михальченко");
        using var _ = provider;

        await handler.HandleAsync(Message(actor, Guid.NewGuid()), CancellationToken.None);

        var created = Assert.Single(roster.All);
        Assert.Equal("Маргарита Михальченко", created.DisplayName);
        Assert.Equal(actor, created.LinkedActorId);
    }

    [Fact]
    public async Task HandleAsync_WithDesignatedPlaceholder_AlreadyLinkedToADifferentActor_FallsBackToCreatingANewRow()
    {
        var actor = PlatformActorId.New();
        var otherActor = PlatformActorId.New();
        var roster = new FakeStudioInstructorRepository();
        var placeholder = StudioInstructor.Create(Tenant, "Placeholder Instructor");
        placeholder.LinkActor(otherActor);
        roster.All.Add(placeholder);
        var (handler, provider) = Build(roster, actor, "Маргарита Михальченко");
        using var _ = provider;

        await handler.HandleAsync(Message(actor, placeholder.Id.Value), CancellationToken.None);

        Assert.Equal(2, roster.All.Count); // the placeholder, untouched, plus a new row for `actor`
        Assert.Equal(otherActor, placeholder.LinkedActorId); // never overwritten
        var created = Assert.Single(roster.All, i => i != placeholder);
        Assert.Equal(actor, created.LinkedActorId);
    }

    [Fact]
    public async Task HandleAsync_WithDesignatedPlaceholder_Redelivered_DoesNotThrow_OrCreateASecondRow()
    {
        var actor = PlatformActorId.New();
        var roster = new FakeStudioInstructorRepository();
        var placeholder = StudioInstructor.Create(Tenant, "Placeholder Instructor");
        roster.All.Add(placeholder);
        var (handler, provider) = Build(roster, actor, "Маргарита Михальченко");
        using var _ = provider;

        await handler.HandleAsync(Message(actor, placeholder.Id.Value), CancellationToken.None);
        await handler.HandleAsync(Message(actor, placeholder.Id.Value), CancellationToken.None);

        Assert.Single(roster.All);
        Assert.Equal(actor, placeholder.LinkedActorId);
    }

    private static (CollaborationActivatedInstructorRosterHandler Handler, ServiceProvider Provider) Build(
        FakeStudioInstructorRepository roster, PlatformActorId actor, string? displayName, bool activate = true)
    {
        var profiles = Substitute.For<IPractitionerProfileRepository>();
        PractitionerProfile? found = null;
        if (displayName is not null)
        {
            var profile = PractitionerProfile.Create(actor, displayName);
            if (activate)
            {
                profile.AddDiscipline(new PractitionerDiscipline("Vinyasa", "Yoga", DisciplineElement.Wood));
                profile.Activate();
            }
            found = profile;
        }
        // FindByActorAsync deliberately, not the Active-only GetByActorIdsAsync — a Suspended/Draft
        // profile must still be found (the fixture never activates it in the status-independence test).
        profiles.FindByActorAsync(actor, Arg.Any<CancellationToken>()).Returns(found);

        var services = new ServiceCollection();
        services.AddSingleton<IStudioInstructorRepository>(roster);
        services.AddSingleton(profiles);
        services.AddScoped<LinkInstructorActorHandler>();
        var provider = services.BuildServiceProvider();

        var handler = new CollaborationActivatedInstructorRosterHandler(
            provider.GetRequiredService<IServiceScopeFactory>(),
            NullLogger<CollaborationActivatedInstructorRosterHandler>.Instance);

        return (handler, provider);
    }

    private static OutboxMessage Message(PlatformActorId actor, Guid? targetStudioInstructorId = null) =>
        OutboxMessage.For(
            Tenant,
            "FlowOS.Modules.Practitioner.Domain.Events.CollaborationActivated",
            JsonSerializer.Serialize(new
            {
                CollaborationId = new { Value = Guid.NewGuid() },
                TenantId = new { Value = Tenant.Value },
                PractitionerActorId = new { Value = actor.Value },
                TargetStudioInstructorId = targetStudioInstructorId,
                OccurredAt = DateTimeOffset.UtcNow,
            }),
            DateTimeOffset.UtcNow);

    private sealed class FakeStudioInstructorRepository : IStudioInstructorRepository
    {
        public List<StudioInstructor> All { get; } = [];

        public Task<StudioInstructor?> FindAsync(FlowOS.Modules.Scheduling.Domain.ValueObjects.StudioInstructorId id, TenantId tenantId, CancellationToken ct)
            => Task.FromResult(All.FirstOrDefault(i => i.Id == id && i.TenantId == tenantId));
        public Task<IReadOnlyList<StudioInstructor>> GetByTenantAsync(TenantId tenantId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StudioInstructor>>(All.Where(i => i.TenantId == tenantId).ToList());
        public Task<IReadOnlyList<StudioInstructor>> GetByLinkedActorIdsAsync(IReadOnlyList<PlatformActorId> actorIds, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StudioInstructor>>(All.Where(i => i.LinkedActorId.HasValue && actorIds.Contains(i.LinkedActorId.Value)).ToList());
        public Task<IReadOnlyList<StudioInstructor>> GetByIdsAsync(IReadOnlyList<FlowOS.Modules.Scheduling.Domain.ValueObjects.StudioInstructorId> ids, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<StudioInstructor>>(All.Where(i => ids.Contains(i.Id)).ToList());
        public Task AddAsync(StudioInstructor instructor, CancellationToken ct) { All.Add(instructor); return Task.CompletedTask; }
        public Task RemoveAsync(StudioInstructor instructor, CancellationToken ct) { All.Remove(instructor); return Task.CompletedTask; }
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }
}
