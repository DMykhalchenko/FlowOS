using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Practitioner.Domain.Invitations;
using Xunit;

namespace FlowOS.Tests.Unit.Practitioner.Domain;

// #7437 — DEC-258 D23-L3: the invitation of an instructor without an account, by phone.
public sealed class InstructorInvitationTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly Guid Target = Guid.NewGuid();
    private static readonly DateTimeOffset Now = new(2026, 11, 1, 10, 0, 0, TimeSpan.Zero);

    private static InstructorInvitation Issue(string phone = "+380671234567")
        => InstructorInvitation.Issue(Tenant, Target, phone, "Olena", Now);

    [Fact]
    public void Issue_StoresCanonicalPhoneAndStartsPending()
    {
        var invitation = Issue("067 123 45 67");

        Assert.Equal("+380671234567", invitation.Phone);
        Assert.Equal(InstructorInvitationStatus.Pending, invitation.Status);
        Assert.Equal(Now + InstructorInvitation.Lifetime, invitation.ExpiresAt);
        Assert.Single(invitation.DomainEvents.OfType<InstructorInvited>());
    }

    [Theory]
    [InlineData("")]
    [InlineData("not a phone")]
    [InlineData("0123")]
    public void Issue_RefusesAnInvalidPhone(string phone)
    {
        var ex = Assert.Throws<InvalidOperationException>(() => Issue(phone));
        Assert.Equal("practitioner.instructor_invitation_phone_invalid", ex.Message);
    }

    [Fact]
    public void Issue_RefusesEmptyTargetAndEmptyName()
    {
        Assert.Equal("practitioner.instructor_invitation_target_required",
            Assert.Throws<InvalidOperationException>(() =>
                InstructorInvitation.Issue(Tenant, Guid.Empty, "+380671234567", "Olena", Now)).Message);
        Assert.Equal("practitioner.instructor_invitation_name_required",
            Assert.Throws<InvalidOperationException>(() =>
                InstructorInvitation.Issue(Tenant, Target, "+380671234567", "  ", Now)).Message);
    }

    [Fact]
    public void Tokens_AreUnguessableAndDistinct()
    {
        var a = Issue().Token.Value;
        var b = Issue().Token.Value;

        Assert.NotEqual(a, b);
        Assert.True(a.Length >= 43);
        Assert.DoesNotContain('+', a);
        Assert.DoesNotContain('/', a);
    }

    [Fact]
    public void Accept_SpendsThePendingInvitation()
    {
        var invitation = Issue();
        var actor = PlatformActorId.New();

        invitation.Accept(actor, Now.AddDays(1));

        Assert.Equal(InstructorInvitationStatus.Accepted, invitation.Status);
        Assert.Equal(Now.AddDays(1), invitation.AcceptedAt);
        Assert.Equal(actor, invitation.DomainEvents.OfType<InstructorInvitationAccepted>().Single().AcceptedBy);
    }

    [Fact]
    public void Accept_AfterExpiry_Throws()
    {
        var invitation = Issue();

        var ex = Assert.Throws<InvalidOperationException>(
            () => invitation.Accept(PlatformActorId.New(), Now + InstructorInvitation.Lifetime));

        Assert.Equal("practitioner.instructor_invitation_expired", ex.Message);
    }

    [Fact]
    public void Accept_Twice_Throws()
    {
        var invitation = Issue();
        invitation.Accept(PlatformActorId.New(), Now);

        var ex = Assert.Throws<InvalidOperationException>(() => invitation.Accept(PlatformActorId.New(), Now));
        Assert.Equal("practitioner.instructor_invitation_already_accepted", ex.Message);
    }

    [Fact]
    public void Revoke_ThenAccept_Throws()
    {
        var invitation = Issue();
        invitation.Revoke(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => invitation.Accept(PlatformActorId.New(), Now));
        Assert.Equal("practitioner.instructor_invitation_revoked", ex.Message);
    }

    [Fact]
    public void Revoke_IsIdempotent_ButRefusedAfterAcceptance()
    {
        var revoked = Issue();
        revoked.Revoke(Now);
        revoked.Revoke(Now);
        Assert.Single(revoked.DomainEvents.OfType<InstructorInvitationRevoked>());

        var accepted = Issue();
        accepted.Accept(PlatformActorId.New(), Now);
        Assert.Equal("practitioner.instructor_invitation_already_accepted",
            Assert.Throws<InvalidOperationException>(() => accepted.Revoke(Now)).Message);
    }

    [Fact]
    public void Reissue_ReplacesTheTokenSoThePreviousLinkIsDead()
    {
        var invitation = Issue();
        var first = invitation.Token;

        invitation.Reissue("+380509876543", "Olena K", Now.AddDays(3));
        Assert.Equal("Olena K", invitation.InviteeName);

        Assert.NotEqual(first, invitation.Token);
        Assert.Equal("+380509876543", invitation.Phone);
        Assert.Equal(Now.AddDays(3) + InstructorInvitation.Lifetime, invitation.ExpiresAt);
        Assert.Equal(2, invitation.DomainEvents.OfType<InstructorInvited>().Count());
    }

    [Fact]
    public void Reissue_AfterExpiryOrRevocation_ReopensIt()
    {
        var invitation = Issue();
        invitation.Revoke(Now);

        invitation.Reissue("+380671234567", "Olena", Now.AddDays(1));

        Assert.True(invitation.CanBeAccepted(Now.AddDays(1)));
    }

    [Fact]
    public void Reissue_AfterAcceptance_Throws()
    {
        var invitation = Issue();
        invitation.Accept(PlatformActorId.New(), Now);

        Assert.Equal("practitioner.instructor_invitation_already_accepted",
            Assert.Throws<InvalidOperationException>(() => invitation.Reissue("+380671234567", "Olena", Now)).Message);
    }
}
