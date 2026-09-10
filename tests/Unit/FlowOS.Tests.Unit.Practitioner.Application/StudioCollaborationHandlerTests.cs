using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Trust;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Application;

public sealed class StudioCollaborationHandlerTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly PlatformActorId Actor = PlatformActorId.New();

    // #5505 — the studio's own identity as a party to the collaborations it invited.
    private static readonly CollaborationParty AsStudio = CollaborationParty.Studio(Tenant);
    // #5544 — the fixture invites STUDIO→practitioner, so the practitioner is the invitation's addressee.
    private static readonly CollaborationParty AsPractitioner = CollaborationParty.Practitioner(Actor);

    // Matches config/trust/weights.neutral-v1.json's live "PorukaGranted": 1.
    private static readonly ITrustWeightConfig Weights = JsonTrustWeightConfig.FromJson(
        """{ "weightVersion": "neutral-v1", "multiplier": 1.0, "baseDelta": { "PorukaGranted": 1 } }""");

    private static GrantPorukaHandler NewGrantPorukaHandler(
        FakeStudioCollaborationRepository collabRepo, FakeTrustLedgerRepository ledgerRepo) =>
        new(collabRepo, ledgerRepo, new OpenTrustLedgerHandler(ledgerRepo), new AppendActEntryHandler(ledgerRepo, Weights));

    private static async Task<(FakePractitionerProfileRepository profileRepo, FakeStudioCollaborationRepository collabRepo, CollaborationDto invited)>
        SetupActiveProfileAndInviteAsync()
    {
        var profileRepo = new FakePractitionerProfileRepository();
        var collabRepo = new FakeStudioCollaborationRepository();

        var profile = await new CreatePractitionerProfileHandler(profileRepo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena"), CancellationToken.None);
        var profileId = PractitionerProfileId.From(profile.Id);

        await new AddDisciplineHandler(profileRepo, new FakeDisciplineTaxonomyReader())
            .HandleAsync(new AddDisciplineCommand(profileId, "Hatha Yoga", "Yoga"), CancellationToken.None);

        await new ActivatePractitionerProfileHandler(profileRepo)
            .HandleAsync(new ActivatePractitionerProfileCommand(profileId), CancellationToken.None);

        var invited = await new InviteCollaborationHandler(collabRepo, profileRepo)
            .HandleAsync(new InviteCollaborationCommand(
                    Tenant, Actor, profileId, AsStudio), CancellationToken.None);

        return (profileRepo, collabRepo, invited);
    }

    // #2543 — a studio cannot invite the same practitioner twice. The handler had NO such guard, and
    // nothing exposed that: the browse page offered no action at all, so a second invite was never
    // pressed. It would have created a SECOND collaboration row, silently, every time. The defect was
    // invisible precisely because the button did not exist — the mirror image of #2520, where a button
    // existed for a transition the domain refuses.
    [Fact]
    public async Task Invite_WhenAlreadyInvited_IsRefused()
    {
        var (profileRepo, collabRepo, invited) = await SetupActiveProfileAndInviteAsync();
        var profileId = PractitionerProfileId.From(invited.ProfileId);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new InviteCollaborationHandler(collabRepo, profileRepo)
                .HandleAsync(new InviteCollaborationCommand(
                    Tenant, Actor, profileId, AsStudio), CancellationToken.None));

        Assert.Equal("practitioner.collaboration_already_exists", ex.Message);
    }

    // A refusal is finished history, not a live relationship. Asking again after a decline is a legitimate
    // move — a studio may make its case a second time — so the guard must not turn a "no" into a "never".
    [Fact]
    public async Task Invite_AfterTheInviteWasDeclined_IsAllowedAgain()
    {
        var (profileRepo, collabRepo, invited) = await SetupActiveProfileAndInviteAsync();
        var profileId = PractitionerProfileId.From(invited.ProfileId);

        await new DeclineCollaborationHandler(collabRepo)
            .HandleAsync(new DeclineCollaborationCommand(CollaborationId.From(invited.Id), AsPractitioner), CancellationToken.None);

        var again = await new InviteCollaborationHandler(collabRepo, profileRepo)
            .HandleAsync(new InviteCollaborationCommand(
                    Tenant, Actor, profileId, AsStudio), CancellationToken.None);

        Assert.Equal("Invited", again.Status);
    }

    [Fact]
    public async Task Invite_ActiveProfile_CreatesInvitedCollaboration()
    {
        var (_, _, invited) = await SetupActiveProfileAndInviteAsync();

        Assert.Equal("Invited", invited.Status);
        Assert.Equal(Tenant.Value, invited.TenantId);
        Assert.Equal(Actor.Value, invited.PractitionerActorId);
    }

    [Fact]
    public async Task Invite_DraftProfile_Throws()
    {
        var profileRepo = new FakePractitionerProfileRepository();
        var collabRepo = new FakeStudioCollaborationRepository();

        var profile = await new CreatePractitionerProfileHandler(profileRepo)
            .HandleAsync(new CreatePractitionerProfileCommand(Actor, "Olena"), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new InviteCollaborationHandler(collabRepo, profileRepo)
                .HandleAsync(new InviteCollaborationCommand(
                    Tenant, Actor, PractitionerProfileId.From(profile.Id), AsStudio),
                    CancellationToken.None));

        Assert.Equal("practitioner.profile_not_active", ex.Message);
    }

    [Fact]
    public async Task Accept_InvitedCollaboration_ReturnsActive()
    {
        var (_, collabRepo, invited) = await SetupActiveProfileAndInviteAsync();

        var result = await new AcceptCollaborationHandler(collabRepo)
            .HandleAsync(new AcceptCollaborationCommand(CollaborationId.From(invited.Id), AsPractitioner), CancellationToken.None);

        Assert.Equal("Active", result.Status);
    }

    [Fact]
    public async Task Decline_InvitedCollaboration_ReturnsDeclined()
    {
        var (_, collabRepo, invited) = await SetupActiveProfileAndInviteAsync();

        var result = await new DeclineCollaborationHandler(collabRepo)
            .HandleAsync(new DeclineCollaborationCommand(CollaborationId.From(invited.Id), AsPractitioner), CancellationToken.None);

        Assert.Equal("Declined", result.Status);
    }

    [Fact]
    public async Task PauseAndResume_ActiveCollaboration_CyclesStatus()
    {
        var (_, collabRepo, invited) = await SetupActiveProfileAndInviteAsync();
        var id = CollaborationId.From(invited.Id);

        await new AcceptCollaborationHandler(collabRepo)
            .HandleAsync(new AcceptCollaborationCommand(id, AsPractitioner), CancellationToken.None);

        var paused = await new PauseCollaborationHandler(collabRepo)
            .HandleAsync(new PauseCollaborationCommand(id, AsPractitioner), CancellationToken.None);
        Assert.Equal("Paused", paused.Status);

        var resumed = await new ResumeCollaborationHandler(collabRepo)
            .HandleAsync(new ResumeCollaborationCommand(id, AsPractitioner), CancellationToken.None);
        Assert.Equal("Active", resumed.Status);
    }

    [Fact]
    public async Task End_ActiveCollaboration_ReturnsEnded()
    {
        var (_, collabRepo, invited) = await SetupActiveProfileAndInviteAsync();
        var id = CollaborationId.From(invited.Id);

        await new AcceptCollaborationHandler(collabRepo)
            .HandleAsync(new AcceptCollaborationCommand(id, AsPractitioner), CancellationToken.None);

        var result = await new EndCollaborationHandler(collabRepo)
            .HandleAsync(new EndCollaborationCommand(id, "studio.closed", AsStudio), CancellationToken.None);

        Assert.Equal("Ended", result.Status);
    }

    [Fact]
    public async Task GrantPoruka_ActiveCollaboration_SetsPorukaGranted()
    {
        var (_, collabRepo, invited) = await SetupActiveProfileAndInviteAsync();
        var id = CollaborationId.From(invited.Id);

        await new AcceptCollaborationHandler(collabRepo)
            .HandleAsync(new AcceptCollaborationCommand(id, AsPractitioner), CancellationToken.None);

        var result = await NewGrantPorukaHandler(collabRepo, new FakeTrustLedgerRepository())
            .HandleAsync(new GrantPorukaCommand(id, IsEmergingTalent: false, AsStudio), CancellationToken.None);

        Assert.True(result.PorukaGranted);
    }

    [Fact]
    public async Task GrantPoruka_Twice_Throws()
    {
        var (_, collabRepo, invited) = await SetupActiveProfileAndInviteAsync();
        var id = CollaborationId.From(invited.Id);
        var ledgerRepo = new FakeTrustLedgerRepository();

        await new AcceptCollaborationHandler(collabRepo)
            .HandleAsync(new AcceptCollaborationCommand(id, AsPractitioner), CancellationToken.None);
        await NewGrantPorukaHandler(collabRepo, ledgerRepo)
            .HandleAsync(new GrantPorukaCommand(id, IsEmergingTalent: false, AsStudio), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            NewGrantPorukaHandler(collabRepo, ledgerRepo)
                .HandleAsync(new GrantPorukaCommand(id, IsEmergingTalent: false, AsStudio), CancellationToken.None));

        Assert.Equal("studio_collaboration.poruka_already_granted", ex.Message);
    }

    // #4370 (DEC-020, reconciled #4369) — the accountability leg: granting Порука must move the
    // ENDORSING STUDIO's own Довіра, through the real TrustLedger aggregate (only the repository port
    // is faked — never the aggregate itself).
    [Fact]
    public async Task GrantPoruka_AppendsExactlyOneEntry_OnTheStudiosLedger_AtNeutralPlusOne()
    {
        var (_, collabRepo, invited) = await SetupActiveProfileAndInviteAsync();
        var id = CollaborationId.From(invited.Id);
        var ledgerRepo = new FakeTrustLedgerRepository();

        await new AcceptCollaborationHandler(collabRepo)
            .HandleAsync(new AcceptCollaborationCommand(id, AsPractitioner), CancellationToken.None);
        await NewGrantPorukaHandler(collabRepo, ledgerRepo)
            .HandleAsync(new GrantPorukaCommand(id, IsEmergingTalent: false, AsStudio), CancellationToken.None);

        var studioActor = PlatformActorId.From(Tenant.Value);
        var ledger = await ledgerRepo.FindByActorAsync(studioActor, CancellationToken.None);

        Assert.NotNull(ledger);
        var entry = Assert.Single(ledger!.Entries);
        Assert.Equal(TrustActType.PorukaGranted, entry.ActType);
        Assert.Equal(1m, entry.EffectiveDelta);
        Assert.Contains(TrustSubjectRef.From(Actor), entry.Subjects);
    }

    [Fact]
    public async Task GetCollaborationsByTenant_ReturnsMatchingCollaborations()
    {
        var (_, collabRepo, _) = await SetupActiveProfileAndInviteAsync();

        var results = await new GetCollaborationsByTenantHandler(collabRepo)
            .HandleAsync(new GetCollaborationsByTenantQuery(Tenant), CancellationToken.None);

        Assert.Single(results);
        Assert.Equal(Tenant.Value, results[0].TenantId);
    }

    [Fact]
    public async Task Withdraw_NotInvited_Throws()
    {
        var (_, collabRepo, invited) = await SetupActiveProfileAndInviteAsync();
        var id = CollaborationId.From(invited.Id);
        await new AcceptCollaborationHandler(collabRepo)
            .HandleAsync(new AcceptCollaborationCommand(id, AsPractitioner), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new WithdrawCollaborationHandler(collabRepo)
                .HandleAsync(new WithdrawCollaborationCommand(id, AsStudio), CancellationToken.None));

        Assert.Equal("studio_collaboration.not_invited", ex.Message);
    }

    [Fact]
    public async Task End_EmptyReasonCode_Throws()
    {
        var (_, collabRepo, invited) = await SetupActiveProfileAndInviteAsync();
        var id = CollaborationId.From(invited.Id);
        await new AcceptCollaborationHandler(collabRepo)
            .HandleAsync(new AcceptCollaborationCommand(id, AsPractitioner), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new EndCollaborationHandler(collabRepo)
                .HandleAsync(new EndCollaborationCommand(id, "", AsStudio), CancellationToken.None));

        Assert.Equal("studio_collaboration.reason_code_required", ex.Message);
    }

    [Fact]
    public async Task End_AlreadyTerminal_Throws()
    {
        var (_, collabRepo, invited) = await SetupActiveProfileAndInviteAsync();
        var id = CollaborationId.From(invited.Id);
        await new AcceptCollaborationHandler(collabRepo)
            .HandleAsync(new AcceptCollaborationCommand(id, AsPractitioner), CancellationToken.None);
        await new EndCollaborationHandler(collabRepo)
            .HandleAsync(new EndCollaborationCommand(id, "studio.closed", AsStudio), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new EndCollaborationHandler(collabRepo)
                .HandleAsync(new EndCollaborationCommand(id, "studio.closed", AsStudio), CancellationToken.None));

        Assert.Equal("studio_collaboration.already_terminal", ex.Message);
    }

    // #5505 — the authorization the HTTP surface used to lack entirely: the id was the whole
    // credential. A caller who is neither party is refused BY THE HANDLER, so no page or endpoint has to
    // remember to check.
    [Fact]
    public async Task End_ByNonParty_Throws_AndLeavesCollaborationActive()
    {
        var (_, collabRepo, invited) = await SetupActiveProfileAndInviteAsync();
        var id = CollaborationId.From(invited.Id);
        await new AcceptCollaborationHandler(collabRepo)
            .HandleAsync(new AcceptCollaborationCommand(id, AsPractitioner), CancellationToken.None);

        var stranger = CollaborationParty.Caller(PlatformActorId.New(), new TenantId(Guid.NewGuid()));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new EndCollaborationHandler(collabRepo)
                .HandleAsync(new EndCollaborationCommand(id, "studio.closed", stranger), CancellationToken.None));

        Assert.Equal("studio_collaboration.not_a_party", ex.Message);

        var stillThere = await collabRepo.FindAsync(id, CancellationToken.None);
        Assert.Equal(CollaborationStatus.Active, stillThere!.Status);
    }

    [Fact]
    public async Task End_ByThePractitioner_Succeeds()
    {
        var (_, collabRepo, invited) = await SetupActiveProfileAndInviteAsync();
        var id = CollaborationId.From(invited.Id);
        await new AcceptCollaborationHandler(collabRepo)
            .HandleAsync(new AcceptCollaborationCommand(id, AsPractitioner), CancellationToken.None);

        var result = await new EndCollaborationHandler(collabRepo).HandleAsync(
            new EndCollaborationCommand(id, "studio.closed", CollaborationParty.Practitioner(Actor)),
            CancellationToken.None);

        Assert.Equal("Ended", result.Status);
    }

    [Fact]
    public async Task Resume_NotPaused_Throws()
    {
        var (_, collabRepo, invited) = await SetupActiveProfileAndInviteAsync();
        var id = CollaborationId.From(invited.Id);
        await new AcceptCollaborationHandler(collabRepo)
            .HandleAsync(new AcceptCollaborationCommand(id, AsPractitioner), CancellationToken.None);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new ResumeCollaborationHandler(collabRepo)
                .HandleAsync(new ResumeCollaborationCommand(id, AsPractitioner), CancellationToken.None));

        Assert.Equal("studio_collaboration.not_paused", ex.Message);
    }

    [Fact]
    public async Task GrantPoruka_NotActive_Throws()
    {
        var (_, collabRepo, invited) = await SetupActiveProfileAndInviteAsync();
        var id = CollaborationId.From(invited.Id);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            NewGrantPorukaHandler(collabRepo, new FakeTrustLedgerRepository())
                .HandleAsync(new GrantPorukaCommand(id, IsEmergingTalent: false, AsStudio), CancellationToken.None));

        Assert.Equal("studio_collaboration.not_active", ex.Message);
    }

    // #3888 — the practitioner-side half of the catalog's location filter.
    [Fact]
    public async Task GetActiveProfileIdsByTenants_OnlyReturnsProfilesWithAnActiveCollaboration()
    {
        var (_, collabRepo, invited) = await SetupActiveProfileAndInviteAsync();
        var id = CollaborationId.From(invited.Id);
        var profileId = PractitionerProfileId.From(invited.ProfileId);
        await new AcceptCollaborationHandler(collabRepo)
            .HandleAsync(new AcceptCollaborationCommand(id, AsPractitioner), CancellationToken.None);

        var result = await collabRepo.GetActiveProfileIdsByTenantsAsync([Tenant], CancellationToken.None);

        Assert.Equal([profileId], result);
    }

    [Fact]
    public async Task GetActiveProfileIdsByTenants_InvitedNotYetAccepted_IsExcluded()
    {
        var (_, collabRepo, _) = await SetupActiveProfileAndInviteAsync();

        var result = await collabRepo.GetActiveProfileIdsByTenantsAsync([Tenant], CancellationToken.None);

        Assert.Empty(result);
    }

    [Fact]
    public async Task GetActiveProfileIdsByTenants_DifferentTenant_IsExcluded()
    {
        var (_, collabRepo, invited) = await SetupActiveProfileAndInviteAsync();
        var id = CollaborationId.From(invited.Id);
        await new AcceptCollaborationHandler(collabRepo)
            .HandleAsync(new AcceptCollaborationCommand(id, AsPractitioner), CancellationToken.None);

        var result = await collabRepo.GetActiveProfileIdsByTenantsAsync([TenantId.New()], CancellationToken.None);

        Assert.Empty(result);
    }
}
