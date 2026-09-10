using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Practitioner;

namespace FlowOS.Tests.Component;

// #5505 — the one place both surfaces that can end a collaboration build the acting party, so this is
// where the rule «the studio identity only alongside the Host role» is actually decided. The aggregate
// refuses whatever this returns that is not a party; what this class controls is what it is willing to
// CLAIM on the caller's behalf.
public sealed class CollaborationPartyResolverTests
{
    private readonly Guid _tenantId = Guid.NewGuid();
    private readonly Guid _actorId = Guid.NewGuid();

    [Fact]
    public void A_Host_With_A_Tenant_Claim_Carries_The_Studio_Identity()
    {
        var party = CollaborationPartyResolver.From(Principal(role: FlowOSRoles.Host, tenant: _tenantId, actor: null));

        Assert.Equal(_tenantId, party.TenantId!.Value.Value);
        Assert.Null(party.ActorId);
    }

    // Host staff are agents of the Host, not the Host: a tenant claim on its own belongs to anyone the
    // studio signed in, so it must not on its own authorize ending a collaboration.
    [Fact]
    public void A_Tenant_Claim_Without_The_Host_Role_Carries_No_Studio_Identity()
    {
        var party = CollaborationPartyResolver.From(Principal(role: FlowOSRoles.Teacher, tenant: _tenantId, actor: null));

        Assert.Null(party.TenantId);
    }

    [Fact]
    public void An_Actor_Claim_Carries_The_Practitioner_Identity()
    {
        var party = CollaborationPartyResolver.From(Principal(role: FlowOSRoles.Teacher, tenant: null, actor: _actorId));

        Assert.Equal(_actorId, party.ActorId!.Value.Value);
        Assert.Null(party.TenantId);
    }

    // A signed-in person who is neither — the shape the endpoint used to let through with nothing but
    // a collaboration id in the URL.
    [Fact]
    public void A_Principal_With_Neither_Claim_Carries_Nothing()
    {
        var party = CollaborationPartyResolver.From(Principal(role: FlowOSRoles.Student, tenant: null, actor: null));

        Assert.Null(party.ActorId);
        Assert.Null(party.TenantId);
    }

    [Fact]
    public void A_Malformed_Claim_Is_Not_An_Identity()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim("tenant_id", "not-a-guid"),
            new Claim("platform_actor_id", "not-a-guid")
        ], "test"));

        var party = CollaborationPartyResolver.From(user);

        Assert.Null(party.ActorId);
        Assert.Null(party.TenantId);
    }

    private static ClaimsPrincipal Principal(string role, Guid? tenant, Guid? actor)
    {
        var claims = new List<Claim> { new(ClaimTypes.Role, role) };
        if (tenant is { } t) claims.Add(new Claim("tenant_id", t.ToString()));
        if (actor is { } a) claims.Add(new Claim("platform_actor_id", a.ToString()));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
    }
}
