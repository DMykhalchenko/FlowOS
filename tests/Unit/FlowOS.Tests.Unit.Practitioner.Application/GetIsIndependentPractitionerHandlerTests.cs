using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

// #2184 — gates the settings-page Платіжна система/Підписка categories to independent practitioners
// (no Active studio collaboration).
public sealed class GetIsIndependentPractitionerHandlerTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly PlatformActorId Actor = PlatformActorId.New();

    [Fact]
    public async Task NoCollaborations_IsIndependent()
    {
        var repo = new FakeStudioCollaborationRepository();
        var handler = new GetIsIndependentPractitionerHandler(repo);

        Assert.True(await handler.HandleAsync(new GetIsIndependentPractitionerQuery(Actor), CancellationToken.None));
    }

    [Fact]
    public async Task ActiveCollaboration_IsNotIndependent()
    {
        var repo = new FakeStudioCollaborationRepository();
        var collaboration = StudioCollaboration.Invite(Tenant, Actor, new PractitionerProfileId(Guid.NewGuid()));
        collaboration.Accept();
        await repo.AddAsync(collaboration, CancellationToken.None);
        var handler = new GetIsIndependentPractitionerHandler(repo);

        Assert.False(await handler.HandleAsync(new GetIsIndependentPractitionerQuery(Actor), CancellationToken.None));
    }

    [Theory]
    [InlineData("Invited")]
    [InlineData("Paused")]
    [InlineData("Ended")]
    [InlineData("Declined")]
    [InlineData("Withdrawn")]
    public async Task NonActiveCollaboration_IsIndependent(string status)
    {
        var repo = new FakeStudioCollaborationRepository();
        var collaboration = StudioCollaboration.Invite(Tenant, Actor, new PractitionerProfileId(Guid.NewGuid()));
        ApplyStatus(collaboration, status);
        await repo.AddAsync(collaboration, CancellationToken.None);
        var handler = new GetIsIndependentPractitionerHandler(repo);

        Assert.True(await handler.HandleAsync(new GetIsIndependentPractitionerQuery(Actor), CancellationToken.None));
    }

    [Fact]
    public async Task OnlyOtherActorsHaveActiveCollaborations_IsIndependent()
    {
        var repo = new FakeStudioCollaborationRepository();
        var otherActor = PlatformActorId.New();
        var otherActive = StudioCollaboration.Invite(Tenant, otherActor, new PractitionerProfileId(Guid.NewGuid()));
        otherActive.Accept();
        await repo.AddAsync(otherActive, CancellationToken.None);
        var handler = new GetIsIndependentPractitionerHandler(repo);

        Assert.True(await handler.HandleAsync(new GetIsIndependentPractitionerQuery(Actor), CancellationToken.None));
    }

    private static void ApplyStatus(StudioCollaboration collaboration, string status)
    {
        switch (status)
        {
            case "Invited": break;
            case "Paused": collaboration.Accept(); collaboration.Pause(); break;
            case "Ended": collaboration.Accept(); collaboration.End("ops.ended", CollaborationParty.Practitioner(collaboration.PractitionerActorId)); break;
            case "Declined": collaboration.Decline(); break;
            case "Withdrawn": collaboration.Withdraw(); break;
        }
    }
}
