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

    // #5544 — every transition now names the party taking it. The studio sends the invitation here, so
    // the practitioner is the one who may accept or decline it and the studio the one who may withdraw.
    private static readonly CollaborationParty StudioParty = CollaborationParty.Studio(Tenant);
    private static readonly CollaborationParty PractitionerParty = CollaborationParty.Practitioner(Actor);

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
        var collaboration = StudioCollaboration.Invite(Tenant, Actor, new PractitionerProfileId(Guid.NewGuid()), StudioParty);
        collaboration.Accept(PractitionerParty);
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
        var collaboration = StudioCollaboration.Invite(Tenant, Actor, new PractitionerProfileId(Guid.NewGuid()), StudioParty);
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
        var otherActive = StudioCollaboration.Invite(Tenant, otherActor, new PractitionerProfileId(Guid.NewGuid()), StudioParty);
        otherActive.Accept(CollaborationParty.Practitioner(otherActor));
        await repo.AddAsync(otherActive, CancellationToken.None);
        var handler = new GetIsIndependentPractitionerHandler(repo);

        Assert.True(await handler.HandleAsync(new GetIsIndependentPractitionerQuery(Actor), CancellationToken.None));
    }

    private static void ApplyStatus(StudioCollaboration collaboration, string status)
    {
        var practitioner = CollaborationParty.Practitioner(collaboration.PractitionerActorId);
        var studio = CollaborationParty.Studio(collaboration.TenantId);

        switch (status)
        {
            case "Invited": break;
            case "Paused": collaboration.Accept(practitioner); collaboration.Pause(practitioner); break;
            case "Ended": collaboration.Accept(practitioner); collaboration.End("ops.ended", CollaborationParty.Practitioner(collaboration.PractitionerActorId)); break;
            case "Declined": collaboration.Decline(practitioner); break;
            case "Withdrawn": collaboration.Withdraw(studio); break;
        }
    }
}
