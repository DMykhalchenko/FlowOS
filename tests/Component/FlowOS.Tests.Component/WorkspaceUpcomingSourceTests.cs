using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Feed;
using FlowOS.Web.Profile;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #5605 — an EMPTY discipline filter means UNFILTERED to GetPublicOpenSlotsQuery, so a student who chose
// no disciplines must never reach the query: the widget would list every class on the platform under a
// heading promising the student's own. The scope factory is the observable — the discovery read opens a
// scope before anything else, so "no scope opened" is "no query ran".
public sealed class WorkspaceUpcomingSourceTests
{
    [Fact]
    public async Task StudentWithNoDisciplines_NeverQueriesDiscovery()
    {
        var scopes = Substitute.For<IServiceScopeFactory>();
        var sut = Build(scopes, Profile([]));

        var items = await sut.GetAsync(new PlatformActorId(Guid.NewGuid()), null, CancellationToken.None);

        Assert.Empty(items);
        scopes.DidNotReceive().CreateScope();
    }

    [Fact]
    public async Task Control_StudentWithDisciplines_QueriesDiscovery()
    {
        var scopes = Substitute.For<IServiceScopeFactory>();
        var sut = Build(scopes, Profile(["yoga"]));

        await sut.GetAsync(new PlatformActorId(Guid.NewGuid()), null, CancellationToken.None);

        scopes.Received(1).CreateScope();
    }

    private static WorkspaceUpcomingSource Build(IServiceScopeFactory scopes, StudentProfileDto profile)
    {
        var students = Substitute.For<IStudentClient>();
        students.GetOwnProfileAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(profile);
        var discovery = new DiscoveryFeedSource(Substitute.For<IPersonAvatarClient>(), scopes);
        return new WorkspaceUpcomingSource(
            students, discovery, TimeProvider.System, NullLogger<WorkspaceUpcomingSource>.Instance);
    }

    private static StudentProfileDto Profile(IReadOnlyList<string> disciplines) => new(
        Guid.NewGuid(), Guid.NewGuid(), "Студентка", "Active", disciplines, false, null, DateTimeOffset.UtcNow);
}
