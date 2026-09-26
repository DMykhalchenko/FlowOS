using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Feed;
using FlowOS.Web.Leasing;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.Configuration;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #4646 — «Оренда». #5698 — the row's subject is the GRANTEE; their face (Lease.GranteeActorId) fills
// the person slot the title already names them in.
public sealed class HostLeasesFeedSourceTests
{
    private static readonly TenantId TenantId = new(Guid.NewGuid());
    private static readonly TimeProvider Clock = TimeProvider.System;
    private static readonly StudioTime StudioClock = new(new ConfigurationBuilder().Build());

    [Fact]
    public async Task GetAsync_AGranteeWithAFace_CarriesItOnTheRow()
    {
        var granteeActorId = Guid.NewGuid();
        var lease = Lease(granteeActorId);
        var source = Source([lease], new Dictionary<Guid, string> { [granteeActorId] = "media/grantee.jpg" });

        var item = Assert.Single(await source.GetAsync(TenantId, CancellationToken.None));

        Assert.Equal("media/grantee.jpg", item.InstructorPhotoUrl);
    }

    // #5698 — negative control: a grantee nobody uploaded a photo for stays null.
    [Fact]
    public async Task GetAsync_AGranteeWithNoFace_StaysNull()
    {
        var lease = Lease(Guid.NewGuid());
        var source = Source([lease], faces: null);

        var item = Assert.Single(await source.GetAsync(TenantId, CancellationToken.None));

        Assert.Null(item.InstructorPhotoUrl);
    }

    private static HostLeaseDto Lease(Guid granteeActorId) => new(
        Guid.NewGuid(), TenantId.Value, "Studio", granteeActorId, "Ruslan T.",
        HallId: null, HallName: null,
        EffectiveFromUtc: DateTimeOffset.UtcNow.AddDays(-1), EffectiveToUtc: DateTimeOffset.UtcNow.AddDays(30),
        RateKopecks: 50000, Status: "Active", ProposedAt: DateTimeOffset.UtcNow.AddDays(-5),
        AcceptedAt: DateTimeOffset.UtcNow.AddDays(-4), TerminatedAt: null, EndReasonCode: null);

    private static HostLeasesFeedSource Source(IReadOnlyList<HostLeaseDto> leases, IReadOnlyDictionary<Guid, string>? faces)
    {
        var client = Substitute.For<IHostLeaseClient>();
        client.GetForStudioAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(leases);
        return new HostLeasesFeedSource(client, Clock, new FakePersonAvatarClient(faces), StudioClock);
    }
}
