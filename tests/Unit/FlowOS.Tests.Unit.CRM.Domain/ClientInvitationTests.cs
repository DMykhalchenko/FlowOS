using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.Events;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Domain;

// #2168 — these guards are not an internal detail: the client card's «Запросити як учня» key and the
// /invite/{token} endpoint both decide what to do by asking THEM. A guard that quietly says yes to an expired
// token is a door that opens for a link someone pasted into a group chat two months ago.
public sealed class ClientInvitationTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly ClientId Client = new(Guid.NewGuid());
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());
    private static readonly DateTimeOffset Now = new(2026, 7, 13, 12, 0, 0, TimeSpan.Zero);

    private static ClientInvitation Issued() => ClientInvitation.Issue(Tenant, Client, Now);

    [Fact]
    public void Issue_MintsAPendingInvitationThatExpires()
    {
        var invitation = Issued();

        Assert.Equal(ClientInvitationStatus.Pending, invitation.Status);
        Assert.Equal(Now + ClientInvitation.Lifetime, invitation.ExpiresAt);
        Assert.True(invitation.CanBeAccepted(Now));
        Assert.Contains(invitation.DomainEvents, e => e is ClientInvited);
    }

    // The token is the credential — it travels alone through a channel we don't own. Two invitations must
    // never collide, and a token must not be derivable from having seen another one.
    [Fact]
    public void EachInvitation_HasItsOwnUnguessableToken()
    {
        var tokens = Enumerable.Range(0, 50).Select(_ => Issued().Token.Value).ToList();

        Assert.Equal(50, tokens.Distinct().Count());
        Assert.All(tokens, t => Assert.True(t.Length >= 40));
        Assert.All(tokens, t => Assert.DoesNotContain('/', t));  // survives being pasted into a URL
        Assert.All(tokens, t => Assert.DoesNotContain('+', t));
    }

    [Fact]
    public void Accept_SpendsTheInvitation_AndRecordsWho()
    {
        var invitation = Issued();

        invitation.Accept(Actor, Now.AddDays(1));

        Assert.Equal(ClientInvitationStatus.Accepted, invitation.Status);
        Assert.Equal(Actor, invitation.AcceptedBy);
        Assert.False(invitation.CanBeAccepted(Now.AddDays(1)));
        Assert.Contains(invitation.DomainEvents, e => e is ClientInvitationAccepted);
    }

    // A double-submitted registration form, or the link opened in two tabs, must not read as "someone else
    // already used this" — to the person, it is the same single act.
    [Fact]
    public void Accept_IsIdempotentForTheSamePerson()
    {
        var invitation = Issued();
        invitation.Accept(Actor, Now);

        invitation.Accept(Actor, Now.AddMinutes(1));

        Assert.Equal(ClientInvitationStatus.Accepted, invitation.Status);
    }

    [Fact]
    public void Accept_RefusesASecondPerson()
    {
        var invitation = Issued();
        invitation.Accept(Actor, Now);

        var ex = Assert.Throws<InvalidOperationException>(
            () => invitation.Accept(new PlatformActorId(Guid.NewGuid()), Now));

        Assert.Equal("crm.invitation_already_accepted", ex.Message);
    }

    [Fact]
    public void Accept_RefusesAnExpiredInvitation()
    {
        var invitation = Issued();

        var ex = Assert.Throws<InvalidOperationException>(
            () => invitation.Accept(Actor, Now + ClientInvitation.Lifetime));

        Assert.Equal("crm.invitation_expired", ex.Message);
        Assert.True(invitation.IsExpired(Now + ClientInvitation.Lifetime));
    }

    [Fact]
    public void Accept_RefusesARevokedInvitation()
    {
        var invitation = Issued();
        invitation.Revoke(Now);

        var ex = Assert.Throws<InvalidOperationException>(() => invitation.Accept(Actor, Now));

        Assert.Equal("crm.invitation_revoked", ex.Message);
    }

    // The moment BEFORE expiry still works — an invitation that expired a tick early would be a link that
    // stopped working while the person was typing their password.
    [Fact]
    public void AnInvitation_IsLiveRightUpToItsExpiry()
    {
        var invitation = Issued();

        Assert.True(invitation.CanBeAccepted(invitation.ExpiresAt.AddSeconds(-1)));
        Assert.False(invitation.CanBeAccepted(invitation.ExpiresAt));
    }

    [Fact]
    public void Revoke_RefusesAnInvitationAlreadySpent()
    {
        var invitation = Issued();
        invitation.Accept(Actor, Now);

        var ex = Assert.Throws<InvalidOperationException>(() => invitation.Revoke(Now));

        Assert.Equal("crm.invitation_already_accepted", ex.Message);
    }

    [Fact]
    public void Revoke_IsIdempotent()
    {
        var invitation = Issued();
        invitation.Revoke(Now);
        invitation.Revoke(Now);

        Assert.Equal(ClientInvitationStatus.Revoked, invitation.Status);
    }

    [Fact]
    public void AnInvitation_IsTenantOwned()
    {
        var invitation = Issued();

        var owned = Assert.IsAssignableFrom<ITenantOwned>(invitation);
        Assert.Equal(Tenant, owned.TenantId);
        Assert.Equal(Client, invitation.ClientId);
    }
}
