// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7431 S6a — who a teacher may send a hosting request to: an Active collaboration AND a roster entry linked to her in that studio (DEC-254). The send command does not check
// eligibility, so this read is the gate the wizard stands behind.
public sealed class HostingRequestClientTests
{
    private static readonly PlatformActorId Teacher = PlatformActorId.New();

    private static CollaborationDto Collaboration(Guid tenant, string name, string status = "Active") =>
        new(Guid.NewGuid(), tenant, Teacher.Value, Guid.NewGuid(), status, false, TenantName: name);

    private static StudioInstructor LinkedRosterEntry(TenantId tenant)
    {
        var entry = StudioInstructor.Create(tenant, "Марія");
        entry.LinkActor(Teacher);
        return entry;
    }

    private static HostingRequestClient ClientFor(IReadOnlyList<CollaborationDto> collaborations, IReadOnlyList<StudioInstructor> roster)
    {
        var collabClient = Substitute.For<ICollaborationClient>();
        collabClient.GetActiveCollaborationsAsync(Teacher, Arg.Any<CancellationToken>()).Returns(collaborations.Where(c => c.Status == "Active").ToList());
        var instructors = Substitute.For<IStudioInstructorRepository>();
        instructors.GetByLinkedActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>()).Returns(roster);

        var services = new ServiceCollection();
        services.AddSingleton(collabClient);
        services.AddSingleton(instructors);
        return new HostingRequestClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), Microsoft.Extensions.Logging.Abstractions.NullLogger<HostingRequestClient>.Instance);
    }

    [Fact]
    public async Task AStudioWithAnActiveCollaborationAndALinkedRosterEntry_IsOffered()
    {
        var studio = TenantId.New();

        var result = await ClientFor([Collaboration(studio.Value, "Йога-лофт «Тиша»")], [LinkedRosterEntry(studio)])
            .GetRequestableStudiosAsync(Teacher, CancellationToken.None);

        var offered = Assert.Single(result);
        Assert.Equal(studio.Value, offered.TenantId);
        Assert.Equal("Йога-лофт «Тиша»", offered.Name);
    }

    [Fact]
    public async Task AnActiveCollaborationWithNoLinkedRosterEntry_IsNotOffered()
    {
        var studio = TenantId.New();

        var result = await ClientFor([Collaboration(studio.Value, "Студія «Рух»")], [])
            .GetRequestableStudiosAsync(Teacher, CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task ALinkedRosterEntryWithoutAnActiveCollaboration_IsNotOffered()
    {
        var studio = TenantId.New();

        var result = await ClientFor([Collaboration(studio.Value, "Студія «Рух»", status: "Paused")], [LinkedRosterEntry(studio)])
            .GetRequestableStudiosAsync(Teacher, CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task OnlyTheStudioWhereBothHold_IsOffered_AndTheListIsByName()
    {
        var withRoster = TenantId.New();
        var withoutRoster = TenantId.New();
        var other = TenantId.New();

        var result = await ClientFor(
                [Collaboration(withRoster.Value, "Яблуня"), Collaboration(withoutRoster.Value, "Без запису"), Collaboration(other.Value, "Абрикос")],
                [LinkedRosterEntry(withRoster), LinkedRosterEntry(other)])
            .GetRequestableStudiosAsync(Teacher, CancellationToken.None);

        Assert.Equal(["Абрикос", "Яблуня"], result.Select(s => s.Name));
    }

    // Review of #8232: the list is read when the wizard opens; the right to ask is asked AGAIN at send, before a draft is made. The services hold no scheduling handlers, so a
    // send that got past the check would fail on resolving one — with another message; the right one proves the refusal came first.
    [Fact]
    public async Task Sending_ToAStudioThatIsNoLongerAskable_IsRefused_BeforeAnythingIsMade()
    {
        var studio = TenantId.New();
        var client = ClientFor([Collaboration(studio.Value, "Студія «Рух»", status: "Ended")], [LinkedRosterEntry(studio)]);
        var draft = new HostingRequestDraft("Запит", DateTimeOffset.UtcNow.AddDays(3), DateTimeOffset.UtcNow.AddDays(3).AddHours(1), 10, "Hatha", null, null, FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson, null, null);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => client.SendRequestAsync(Teacher, studio.Value, draft, CancellationToken.None));

        Assert.Equal("slot_hosting.studio_not_askable", ex.Message);
    }

    // #7431 S6d — the studio's side asks FIRST whether the person owns or administers THAT studio (the account's answer); anyone else reads «not found» and no handler is reached. The services
    // hold no scheduling handlers, so a call that got past the check would fail on resolving one, with another message.
    private static HostingRequestClient StudioClientFor(bool mayAnswer)
    {
        var authority = Substitute.For<FlowOS.BuildingBlocks.Application.Platform.ISpaceAuthority>();
        authority.IsOwnerOrAdminAsync(Teacher, Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(mayAnswer);
        var services = new ServiceCollection();
        services.AddSingleton(authority);
        return new HostingRequestClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), Microsoft.Extensions.Logging.Abstractions.NullLogger<HostingRequestClient>.Instance);
    }

    [Fact]
    public async Task ASomeoneWhoDoesNotRunTheStudio_ReadsNotFound()
    {
        var found = await StudioClientFor(mayAnswer: false).GetForStudioAsync(Teacher, Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None);

        Assert.Null(found);
    }

    [Fact]
    public async Task ASomeoneWhoDoesNotRunTheStudio_CannotConfirmOrDecline()
    {
        var client = StudioClientFor(mayAnswer: false);

        var confirm = await Assert.ThrowsAsync<InvalidOperationException>(() => client.ConfirmAsync(Teacher, Guid.NewGuid(), Guid.NewGuid(), null, CancellationToken.None));
        var decline = await Assert.ThrowsAsync<InvalidOperationException>(() => client.DeclineAsync(Teacher, Guid.NewGuid(), Guid.NewGuid(), CancellationToken.None));

        Assert.Equal("slot_hosting.not_found", confirm.Message);
        Assert.Equal("slot_hosting.not_found", decline.Message);
    }

    // #8266 c — «Надіслати студії» on a draft she reopened. The studio is the one the STORED draft names, so the askable check cannot be steered by the caller, and a refused send
    // leaves her draft where it was.
    private static readonly DateTimeOffset Start = DateTimeOffset.UtcNow.AddDays(2);

    private static ScheduleSlot StoredDraft(PlatformActorId owner, TenantId studio) =>
        ScheduleSlot.CreateHostingRequestDraft(owner, studio, "Гостьове заняття", new TimeRange(Start, Start.AddHours(1)), 10, "Hatha");

    private static HostingRequestDraft Edited() =>
        new("Гостьове заняття", Start, Start.AddHours(1), 10, "Hatha", null, null, FlowOS.BuildingBlocks.Domain.Online.ClassFormat.InPerson, null, null);

    private static (HostingRequestClient Client, IScheduleSlotRepository Slots, ISlotHostingRequestRepository Requests) ClientWithDraft(ScheduleSlot draft, TenantId askableStudio)
    {
        var collabClient = Substitute.For<ICollaborationClient>();
        collabClient.GetActiveCollaborationsAsync(Teacher, Arg.Any<CancellationToken>()).Returns([Collaboration(askableStudio.Value, "Студія")]);
        var instructors = Substitute.For<IStudioInstructorRepository>();
        instructors.GetByLinkedActorIdsAsync(Arg.Any<IReadOnlyList<PlatformActorId>>(), Arg.Any<CancellationToken>()).Returns([LinkedRosterEntry(askableStudio)]);
        var slots = Substitute.For<IScheduleSlotRepository>();
        slots.FindByIdAsync(draft.Id, Arg.Any<CancellationToken>()).Returns(draft);
        var requests = Substitute.For<ISlotHostingRequestRepository>();

        var services = new ServiceCollection();
        services.AddSingleton(collabClient);
        services.AddSingleton(instructors);
        services.AddSingleton(slots);
        services.AddSingleton(requests);
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<GetOwnHostingRequestDraftHandler>();
        services.AddScoped<ReviseHostingRequestDraftHandler>();
        services.AddScoped<SendSlotHostingRequestFromDraftHandler>();
        var client = new HostingRequestClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), Microsoft.Extensions.Logging.Abstractions.NullLogger<HostingRequestClient>.Instance);
        return (client, slots, requests);
    }

    [Fact]
    public async Task SendingAReopenedDraft_ToAStudioNoLongerAskable_IsRefused_AndTheDraftIsLeftAlone()
    {
        var draft = StoredDraft(Teacher, TenantId.New());
        var (client, slots, requests) = ClientWithDraft(draft, askableStudio: TenantId.New());

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.SendExistingRequestDraftAsync(Teacher, draft.Id.Value, Edited(), CancellationToken.None));

        Assert.Equal(FlowOS.BuildingBlocks.Application.Errors.DomainErrorCodes.SlotHosting.StudioNotAskable, ex.Message);
        await slots.DidNotReceive().RemoveAsync(Arg.Any<ScheduleSlot>(), Arg.Any<CancellationToken>());
        await slots.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
        await requests.DidNotReceive().AddAsync(Arg.Any<SlotHostingRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SendingSomeoneElsesDraft_ReadsAsNotFound()
    {
        var studio = TenantId.New();
        var draft = StoredDraft(PlatformActorId.New(), studio);
        var (client, slots, requests) = ClientWithDraft(draft, askableStudio: studio);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            client.SendExistingRequestDraftAsync(Teacher, draft.Id.Value, Edited(), CancellationToken.None));

        Assert.Equal("schedule.slot_not_found", ex.Message);
        await requests.DidNotReceive().AddAsync(Arg.Any<SlotHostingRequest>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SendingAReopenedDraft_ToTheStudioItNames_FilesTheRequest()
    {
        var studio = TenantId.New();
        var draft = StoredDraft(Teacher, studio);
        var (client, _, requests) = ClientWithDraft(draft, askableStudio: studio);

        await client.SendExistingRequestDraftAsync(Teacher, draft.Id.Value, Edited(), CancellationToken.None);

        await requests.Received(1).AddAsync(Arg.Is<SlotHostingRequest>(r => r.TenantId == studio), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ReadingAReopenedDraft_NamesTheStudio_AndAMissingStudioReadsAsNoDraft()
    {
        var studio = TenantId.New();
        var draft = StoredDraft(Teacher, studio);
        var (_, slots, _) = ClientWithDraft(draft, askableStudio: studio);
        var tenants = Substitute.For<FlowOS.Modules.Platform.Application.Tenants.ITenantRepository>();
        var services = new ServiceCollection();
        services.AddSingleton(slots);
        services.AddSingleton(tenants);
        services.AddScoped<GetOwnHostingRequestDraftHandler>();
        var client = new HostingRequestClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), Microsoft.Extensions.Logging.Abstractions.NullLogger<HostingRequestClient>.Instance);

        Assert.Null(await client.GetRequestDraftAsync(Teacher, draft.Id.Value, CancellationToken.None));

        tenants.FindAsync(studio, Arg.Any<CancellationToken>()).Returns(FlowOS.Modules.Platform.Domain.Tenants.Tenant.Create(studio, "Йога-лофт «Тиша»", "loft"));
        var read = await client.GetRequestDraftAsync(Teacher, draft.Id.Value, CancellationToken.None);

        Assert.NotNull(read);
        Assert.Equal((studio.Value, "Йога-лофт «Тиша»"), (read.StudioTenantId, read.StudioName));
        Assert.Null(await client.GetRequestDraftAsync(PlatformActorId.New(), draft.Id.Value, CancellationToken.None));
    }
}
