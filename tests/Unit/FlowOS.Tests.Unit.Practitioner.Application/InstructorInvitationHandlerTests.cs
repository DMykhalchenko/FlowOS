using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Practitioner.Domain.Invitations;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

// #7437 — DEC-258 D23-L3 / D23-K6: invite an instructor by phone, repeat, revoke, accept.
public sealed class InstructorInvitationHandlerTests
{
    private const string LinkBase = "https://flowos.test/invite/";
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly Guid Target = Guid.NewGuid();

    private readonly FakeInstructorInvitationRepository _invitations = new();
    private readonly FakeInstructorInvitationDelivery _delivery = new();
    private readonly FakePractitionerProfileRepository _profiles = new();
    private readonly FakeStudioCollaborationRepository _collaborations = new();

    private InviteInstructorByPhoneHandler InviteHandler => new(_invitations, _delivery);

    private AcceptInstructorInvitationHandler AcceptHandler => new(_invitations, _profiles, _collaborations);

    private Task<InstructorInvitationIssued> InviteAsync(string phone = "+380671234567")
        => InviteHandler.HandleAsync(
            new InviteInstructorByPhoneCommand(Tenant, Target, "Olena", phone, LinkBase), CancellationToken.None);

    [Fact]
    public async Task Invite_WithSmsKey_SendsTheLinkAndReportsNoError()
    {
        var issued = await InviteAsync();

        Assert.Null(issued.ErrorCode);
        Assert.Equal(InstructorInvitationDeliveryOutcome.Sent, issued.Delivery);
        var sent = Assert.Single(_delivery.Sent);
        Assert.Equal("+380671234567", sent.Phone);
        Assert.Equal(LinkBase + issued.Token, sent.Link);
    }

    [Fact]
    public async Task Invite_WithoutSmsKey_ReturnsTheTypedErrorAndAStillValidLink()
    {
        _delivery.Outcome = InstructorInvitationDeliveryOutcome.SmsNotConfigured;

        var issued = await InviteAsync();

        Assert.Equal("practitioner.instructor_invitation_sms_unavailable", issued.ErrorCode);
        Assert.False(string.IsNullOrEmpty(issued.Token));
        var stored = Assert.Single(_invitations.All);
        Assert.Equal(InstructorInvitationStatus.Pending, stored.Status);
        Assert.Equal(issued.Token, stored.Token.Value);
    }

    [Fact]
    public async Task Invite_WhenTheProviderFails_ReportsTheSendErrorAndKeepsTheInvitation()
    {
        _delivery.Outcome = InstructorInvitationDeliveryOutcome.SendFailed;

        var issued = await InviteAsync();

        Assert.Equal("practitioner.instructor_invitation_sms_failed", issued.ErrorCode);
        Assert.Single(_invitations.All);
    }

    [Fact]
    public async Task Invite_Twice_ReusesTheRowAndKillsTheFirstLink()
    {
        var first = await InviteAsync();
        var second = await InviteAsync("+380509876543");

        var stored = Assert.Single(_invitations.All);
        Assert.NotEqual(first.Token, second.Token);
        Assert.Equal(second.Token, stored.Token.Value);
        Assert.Equal("+380509876543", stored.Phone);
        Assert.Null(await _invitations.FindByTokenAsync(new InstructorInvitationToken(first.Token), CancellationToken.None));
    }

    [Fact]
    public async Task Invite_WithAnInvalidPhone_StoresNothingAndSendsNothing()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => InviteAsync("abc"));

        Assert.Empty(_invitations.All);
        Assert.Empty(_delivery.Sent);
    }

    [Fact]
    public async Task Revoke_MakesTheLinkUnacceptable()
    {
        var issued = await InviteAsync();

        await new RevokeInstructorInvitationHandler(_invitations)
            .HandleAsync(new RevokeInstructorInvitationCommand(Tenant, issued.InvitationId), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => AcceptHandler.HandleAsync(
            new AcceptInstructorInvitationCommand(issued.Token, PlatformActorId.New()), CancellationToken.None));
        Assert.Equal("practitioner.instructor_invitation_revoked", ex.Message);
        Assert.Empty(await _collaborations.GetByTenantAsync(Tenant, 0, 10, CancellationToken.None));
    }

    [Fact]
    public async Task Revoke_OfAnotherTenantsInvitation_IsNotFound()
    {
        var issued = await InviteAsync();

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new RevokeInstructorInvitationHandler(_invitations).HandleAsync(
                new RevokeInstructorInvitationCommand(new TenantId(Guid.NewGuid()), issued.InvitationId), CancellationToken.None));
        Assert.Equal("practitioner.instructor_invitation_not_found", ex.Message);
    }

    [Fact]
    public async Task Accept_CreatesTheProfileAndAnActiveCollaborationCarryingThePlaceholder()
    {
        var issued = await InviteAsync();
        var actor = PlatformActorId.New();

        var accepted = await AcceptHandler.HandleAsync(
            new AcceptInstructorInvitationCommand(issued.Token, actor), CancellationToken.None);

        Assert.Equal(Tenant, accepted.TenantId);
        Assert.Equal(Target, accepted.TargetStudioInstructorId);
        Assert.NotNull(await _profiles.FindByActorAsync(actor, CancellationToken.None));
        var collaboration = Assert.Single(await _collaborations.GetByActorAsync(actor, CancellationToken.None));
        Assert.Equal(CollaborationStatus.Active, collaboration.Status);
        Assert.Equal(Target, collaboration.TargetStudioInstructorId);
        // The existing roster handler reacts to this event and links the account to the placeholder.
        Assert.Equal(Target, collaboration.DomainEvents.OfType<CollaborationActivated>().Single().TargetStudioInstructorId);
        Assert.Equal(InstructorInvitationStatus.Accepted, _invitations.All.Single().Status);
    }

    [Fact]
    public async Task Accept_TwoPeopleInvitedUnderTheSameName_BothGetAProfileWithDistinctSlugs()
    {
        var first = await InviteAsync("+380671234567");
        var second = await InviteHandler.HandleAsync(
            new InviteInstructorByPhoneCommand(Tenant, Guid.NewGuid(), "Olena", "+380671234568", LinkBase), CancellationToken.None);
        var a = PlatformActorId.New();
        var b = PlatformActorId.New();

        await AcceptHandler.HandleAsync(new AcceptInstructorInvitationCommand(first.Token, a), CancellationToken.None);
        await AcceptHandler.HandleAsync(new AcceptInstructorInvitationCommand(second.Token, b), CancellationToken.None);

        var slugA = (await _profiles.FindByActorAsync(a, CancellationToken.None))!.Slug;
        var slugB = (await _profiles.FindByActorAsync(b, CancellationToken.None))!.Slug;
        Assert.NotEqual(slugA, slugB);
    }

    [Fact]
    public async Task Accept_ByAPersonWhoAlreadyHasAProfile_ReusesIt()
    {
        var actor = PlatformActorId.New();
        await new CreatePractitionerProfileHandler(_profiles)
            .HandleAsync(new CreatePractitionerProfileCommand(actor, "Olena K"), CancellationToken.None);
        var issued = await InviteAsync();

        await AcceptHandler.HandleAsync(new AcceptInstructorInvitationCommand(issued.Token, actor), CancellationToken.None);

        var collaboration = Assert.Single(await _collaborations.GetByActorAsync(actor, CancellationToken.None));
        var profile = await _profiles.FindByActorAsync(actor, CancellationToken.None);
        Assert.Equal(profile!.Id, collaboration.ProfileId);
    }

    [Fact]
    public async Task Accept_WhenAlreadyOnThisRoster_RefusesWithoutSpendingTheLink()
    {
        var actor = PlatformActorId.New();
        var first = await InviteAsync();
        await AcceptHandler.HandleAsync(new AcceptInstructorInvitationCommand(first.Token, actor), CancellationToken.None);

        var otherTarget = Guid.NewGuid();
        var second = await InviteHandler.HandleAsync(
            new InviteInstructorByPhoneCommand(Tenant, otherTarget, "Olena", "+380671234567", LinkBase), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => AcceptHandler.HandleAsync(
            new AcceptInstructorInvitationCommand(second.Token, actor), CancellationToken.None));

        Assert.Equal("practitioner.collaboration_already_exists", ex.Message);
        Assert.Equal(InstructorInvitationStatus.Pending,
            _invitations.All.Single(i => i.TargetStudioInstructorId == otherTarget).Status);
    }

    [Fact]
    public async Task Accept_ASpentLinkAgain_IsReportedAsSpent_NotAsADuplicateCollaboration()
    {
        var actor = PlatformActorId.New();
        var issued = await InviteAsync();
        await AcceptHandler.HandleAsync(new AcceptInstructorInvitationCommand(issued.Token, actor), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => AcceptHandler.HandleAsync(
            new AcceptInstructorInvitationCommand(issued.Token, actor), CancellationToken.None));

        Assert.Equal("practitioner.instructor_invitation_already_accepted", ex.Message);
    }

    [Fact]
    public async Task Invite_Repeat_TakesTheCorrectedName()
    {
        await InviteAsync();
        await InviteHandler.HandleAsync(
            new InviteInstructorByPhoneCommand(Tenant, Target, "Olena K", "+380671234567", LinkBase), CancellationToken.None);

        Assert.Equal("Olena K", _invitations.All.Single().InviteeName);
        Assert.Equal("Olena K", _delivery.Sent.Last().Name);
    }

    [Fact]
    public async Task Accept_WithAnUnknownToken_IsNotFound()
    {
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => AcceptHandler.HandleAsync(
            new AcceptInstructorInvitationCommand("nope", PlatformActorId.New()), CancellationToken.None));

        Assert.Equal("practitioner.instructor_invitation_not_found", ex.Message);
    }

    [Fact]
    public async Task Preview_ReportsEachState()
    {
        var handler = new GetInstructorInvitationPreviewHandler(_invitations);
        Assert.Equal(InstructorInvitationPreviewState.NotFound,
            (await handler.HandleAsync("nope", CancellationToken.None)).State);

        var issued = await InviteAsync();
        var pending = await handler.HandleAsync(issued.Token, CancellationToken.None);
        Assert.Equal(InstructorInvitationPreviewState.Pending, pending.State);
        Assert.Equal("Olena", pending.InviteeName);
        Assert.Equal(Tenant, pending.TenantId);
        Assert.Equal(issued.ExpiresAt, pending.ExpiresAt);

        await new RevokeInstructorInvitationHandler(_invitations)
            .HandleAsync(new RevokeInstructorInvitationCommand(Tenant, issued.InvitationId), CancellationToken.None);
        Assert.Equal(InstructorInvitationPreviewState.Revoked,
            (await handler.HandleAsync(issued.Token, CancellationToken.None)).State);
    }
}
