// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

public sealed class TeacherInvitationRateLimiterTests
{
    private static TeacherInvitationRateLimiter CreateLimiter(int issueLimit = 2, int lookupLimit = 2, bool enabled = true)
        => new(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["RateLimiting:TeacherInvitation:Enabled"] = enabled.ToString(),
            ["RateLimiting:TeacherInvitation:IssuePerTeacherPermitLimit"] = issueLimit.ToString(),
            ["RateLimiting:TeacherInvitation:LookupPerIpPermitLimit"] = lookupLimit.ToString(),
        }).Build());

    private static PlatformActorId Teacher() => PlatformActorId.From(Guid.NewGuid());

    [Fact]
    public void TryAcquireIssue_RefusesTheNPlusOnethInvitation_ForTheSameTeacher()
    {
        using var limiter = CreateLimiter(issueLimit: 2);
        var teacher = Teacher();

        Assert.True(limiter.TryAcquireIssue(teacher));
        Assert.True(limiter.TryAcquireIssue(teacher));
        Assert.False(limiter.TryAcquireIssue(teacher));
    }

    [Fact]
    public void TryAcquireIssue_TwoTeachersDoNotShareABudget()
    {
        using var limiter = CreateLimiter(issueLimit: 1);
        var first = Teacher();
        var second = Teacher();

        Assert.True(limiter.TryAcquireIssue(first));
        Assert.False(limiter.TryAcquireIssue(first));
        Assert.True(limiter.TryAcquireIssue(second));
    }

    [Fact]
    public void TryAcquireLookup_RefusesTheNPlusOnethLookup_ForTheSameIp_AndPartitionsByIp()
    {
        using var limiter = CreateLimiter(lookupLimit: 2);

        Assert.True(limiter.TryAcquireLookup("203.0.113.5"));
        Assert.True(limiter.TryAcquireLookup("203.0.113.5"));
        Assert.False(limiter.TryAcquireLookup("203.0.113.5"));
        Assert.True(limiter.TryAcquireLookup("203.0.113.6"));
    }

    [Fact]
    public void IssueAndLookupBudgets_AreIndependent()
    {
        using var limiter = CreateLimiter(issueLimit: 1, lookupLimit: 1);
        var teacher = Teacher();

        Assert.True(limiter.TryAcquireLookup("203.0.113.7"));
        Assert.False(limiter.TryAcquireLookup("203.0.113.7"));
        Assert.True(limiter.TryAcquireIssue(teacher));
    }

    [Fact]
    public void WhenDisabled_NeitherDoorIsLimited()
    {
        using var limiter = CreateLimiter(issueLimit: 1, lookupLimit: 1, enabled: false);
        var teacher = Teacher();

        for (var i = 0; i < 5; i++)
        {
            Assert.True(limiter.TryAcquireIssue(teacher));
            Assert.True(limiter.TryAcquireLookup("203.0.113.8"));
        }
    }

    [Fact]
    public async Task InviteAsync_OverTheLimit_ThrowsTheTypedError_BeforeTouchingAnyHandler()
    {
        using var limiter = CreateLimiter(issueLimit: 1);
        var client = new TeacherStudentInvitationClient(new UnreachableScopeFactory(), limiter);
        var teacher = Teacher();
        Assert.True(limiter.TryAcquireIssue(teacher));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => client.InviteAsync(teacher, "Оксана", "oksana@example.com", CancellationToken.None));

        Assert.Equal(DomainErrorCodes.Relationships.InvitationRateLimited, ex.Message);
    }

    private sealed class UnreachableScopeFactory : IServiceScopeFactory
    {
        public IServiceScope CreateScope() => throw new InvalidOperationException("a refused invitation must not open a DI scope");
    }
}
