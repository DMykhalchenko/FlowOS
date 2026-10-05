using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Domain.Releases;
using FlowOS.Web.Platform;
using Xunit;

namespace FlowOS.Tests.Component;

// #6976 — the role→audience decision (team chat 2026-10-05, Q1-Q5): Teacher is a practitioner, Host is a
// studio, everyone else with an account is a client, and a platform-only account belongs to no audience.
// A pure function, so it is tested here with no database — the Identity query that feeds it real roles is
// IdentityReleaseAudienceRecipientResolver's, exercised against Postgres.
public sealed class ReleaseAudienceMappingTests
{
    [Fact]
    public void Teacher_IsPractitionerOnly()
    {
        var audiences = ReleaseAudienceMapping.AudiencesFor([FlowOSRoles.Teacher]);

        Assert.Equal(new[] { ReleaseAudiences.Practitioner }, audiences.OrderBy(a => a, StringComparer.Ordinal));
    }

    [Fact]
    public void Host_IsStudioOnly()
    {
        var audiences = ReleaseAudienceMapping.AudiencesFor([FlowOSRoles.Host]);

        Assert.Equal(new[] { ReleaseAudiences.Studio }, audiences.OrderBy(a => a, StringComparer.Ordinal));
    }

    [Fact]
    public void Student_IsClient()
    {
        var audiences = ReleaseAudienceMapping.AudiencesFor([FlowOSRoles.Student]);

        Assert.Equal(new[] { ReleaseAudiences.Client }, audiences.OrderBy(a => a, StringComparer.Ordinal));
    }

    [Fact]
    public void NoRoles_IsClient()
    {
        // An account with no facet chosen yet still has an account, so it is a client — "everyone else".
        var audiences = ReleaseAudienceMapping.AudiencesFor([]);

        Assert.Equal(new[] { ReleaseAudiences.Client }, audiences.OrderBy(a => a, StringComparer.Ordinal));
    }

    [Fact]
    public void TeacherAndHost_IsPractitionerAndStudio_NotClient()
    {
        var audiences = ReleaseAudienceMapping.AudiencesFor([FlowOSRoles.Teacher, FlowOSRoles.Host]);

        Assert.Equal(
            new[] { ReleaseAudiences.Practitioner, ReleaseAudiences.Studio },
            audiences.OrderBy(a => a, StringComparer.Ordinal));
        Assert.DoesNotContain(ReleaseAudiences.Client, audiences);
    }

    [Fact]
    public void PlatformOnly_IsNoAudience()
    {
        // An operator login with only platform roles is not a product user and is told nothing.
        var audiences = ReleaseAudienceMapping.AudiencesFor([FlowOSRoles.PlatformAdmin, FlowOSRoles.SupportAdmin]);

        Assert.Empty(audiences);
    }

    [Fact]
    public void PlatformRolePlusFacet_IsNotExcluded()
    {
        // A platform admin who is also a real teacher meets the practitioner audience — the exclusion is for
        // accounts that are ONLY platform roles.
        var audiences = ReleaseAudienceMapping.AudiencesFor([FlowOSRoles.PlatformAdmin, FlowOSRoles.Teacher]);

        Assert.Equal(new[] { ReleaseAudiences.Practitioner }, audiences.OrderBy(a => a, StringComparer.Ordinal));
    }
}
