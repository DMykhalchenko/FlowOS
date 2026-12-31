// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using FlowOS.Web.Integrations;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #13976 — a disconnect takes the click marks kept for that owner, and no other owner's.
public sealed class AdsConversionsDisconnectedHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);

    private readonly IAdClickPermissionRepository _permissions = Substitute.For<IAdClickPermissionRepository>();

    private static OutboxMessage Message<T>(T payload) =>
        OutboxMessage.For(null, typeof(T).FullName!, JsonSerializer.Serialize(payload), Now);

    [Fact]
    public async Task ASpaceDisconnect_ErasesThatSpacesMarks()
    {
        var space = TenantId.New();

        await new SpaceAdsConversionsDisconnectedHandler(_permissions)
            .HandleAsync(Message(new SpaceAdsConversionsDisconnected(space, Now)), CancellationToken.None);

        await _permissions.Received(1).DeleteAllForAsync(new AdsRecipient.Space(space), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task ATeacherDisconnect_ErasesThatTeachersMarks()
    {
        var teacher = PlatformActorId.New();

        await new TeacherAdsConversionsDisconnectedHandler(_permissions)
            .HandleAsync(Message(new TeacherAdsConversionsDisconnected(teacher, Now)), CancellationToken.None);

        await _permissions.Received(1).DeleteAllForAsync(new AdsRecipient.Teacher(teacher), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnUnreadablePayload_FailsLoudly() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => new SpaceAdsConversionsDisconnectedHandler(_permissions)
            .HandleAsync(OutboxMessage.For(null, typeof(SpaceAdsConversionsDisconnected).FullName!, "{}", Now), CancellationToken.None));
}
