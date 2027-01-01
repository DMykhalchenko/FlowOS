// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Web.Integrations;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #13976 — a deleted account takes the teacher's Meta conversions connection with it; an export does not.
public sealed class AdsConversionsGdprErasureHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Actor = new(Guid.NewGuid());

    private readonly IAdsConversionConnectionRepository _connections = Substitute.For<IAdsConversionConnectionRepository>();
    private readonly IAdClickPermissionRepository _permissions = Substitute.For<IAdClickPermissionRepository>();
    private readonly IPendingAdsConversionRepository _pending = Substitute.For<IPendingAdsConversionRepository>();

    private Task HandleAsync(string payload) =>
        new AdsConversionsGdprErasureHandler(new EraseTeacherAdsConversionsHandler(_connections, _permissions, _pending))
            .HandleAsync(OutboxMessage.For(null, typeof(PrivacyRequestCompleted).FullName!, payload, Now), CancellationToken.None);

    private static string Completed(PrivacyRequestType type) =>
        JsonSerializer.Serialize(new PrivacyRequestCompleted(Actor, new PrivacyRequestId(Guid.NewGuid()), type, "operator", Now));

    [Fact]
    public async Task AccountDeletion_RemovesThatPersonsConnection_AndSaves()
    {
        await HandleAsync(Completed(PrivacyRequestType.AccountDeletion));

        await _pending.Received(1).DeleteAllForAsync(new AdsRecipient.Teacher(Actor), Arg.Any<CancellationToken>());
        await _permissions.Received(1).DeleteAllForAsync(new AdsRecipient.Teacher(Actor), Arg.Any<CancellationToken>());
        await _connections.Received(1).RemoveForTeacherAsync(Actor, Arg.Any<CancellationToken>());
        await _connections.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task DataExport_RemovesNothing()
    {
        await HandleAsync(Completed(PrivacyRequestType.DataExport));

        Assert.Empty(_connections.ReceivedCalls());
        Assert.Empty(_permissions.ReceivedCalls());
        Assert.Empty(_pending.ReceivedCalls());
    }

    [Fact]
    public async Task AnUnreadablePayload_FailsLoudly() =>
        await Assert.ThrowsAsync<InvalidOperationException>(() => HandleAsync("{}"));
}
