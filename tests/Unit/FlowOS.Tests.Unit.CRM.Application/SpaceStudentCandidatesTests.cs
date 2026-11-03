// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.CRM.Application;

// #9400 (board NewChat) — the students a space may write to: its linked clients, not blocked. A client with no account has no one to write to.
public sealed class SpaceStudentCandidatesTests
{
    private readonly IClientRepository _clients = Substitute.For<IClientRepository>();
    private readonly TenantId _space = TenantId.New();

    private SpaceStudentCandidates Candidates() => new(_clients);

    [Fact]
    public async Task ALinkedClient_IsListedAsAStudent_WithTheStudiosOwnName()
    {
        var student = PlatformActorId.New();
        _clients.SearchAsync(_space, null, 0, 200, Arg.Any<CancellationToken>())
            .Returns([Client.CreateLinked(_space, student, "ira@example.com", "Ірина Шевчук")]);

        var listed = Assert.Single(await Candidates().ListAsync(_space, default));

        Assert.Equal(student, listed.Person);
        Assert.Equal(SpaceWriteCandidateKind.Student, listed.Kind);
        Assert.Contains("Ірина", listed.Name);
    }

    [Fact]
    public async Task AClientWithNoAccount_IsNotListed()
    {
        _clients.SearchAsync(_space, null, 0, 200, Arg.Any<CancellationToken>())
            .Returns([Client.Create(_space, "Анна", "Мороз", "anna@example.com", gdprConsentGiven: true)]);

        Assert.Empty(await Candidates().ListAsync(_space, default));
    }

    [Fact]
    public async Task ABlockedClient_IsNotListed()
    {
        var blocked = Client.CreateLinked(_space, PlatformActorId.New(), "t@example.com", "Тетяна Гнатюк");
        blocked.Block();
        _clients.SearchAsync(_space, null, 0, 200, Arg.Any<CancellationToken>()).Returns([blocked]);

        Assert.Empty(await Candidates().ListAsync(_space, default));
    }

    [Fact]
    public async Task APageThatIsFull_IsFollowedByTheNext_SoNoStudentIsLostToTheCap()
    {
        var first = Enumerable.Range(0, 200).Select(_ => Client.CreateLinked(_space, PlatformActorId.New(), $"{Guid.NewGuid():N}@example.com", "Учень Один")).ToList();
        var last = Client.CreateLinked(_space, PlatformActorId.New(), "last@example.com", "Остання Учениця");
        _clients.SearchAsync(_space, null, 0, 200, Arg.Any<CancellationToken>()).Returns(first);
        _clients.SearchAsync(_space, null, 200, 200, Arg.Any<CancellationToken>()).Returns([last]);

        var listed = await Candidates().ListAsync(_space, default);

        Assert.Equal(201, listed.Count);
    }
}
