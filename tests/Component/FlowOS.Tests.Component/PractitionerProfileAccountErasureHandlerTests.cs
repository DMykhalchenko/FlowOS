// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Modules.Practitioner.Application.Ports;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #12080 (owner, 04.12) — the executed account deletion erases the practitioner profile, read from the real PrivacyRequestCompleted as the outbox carries it; a data export does not.
public sealed class PractitionerProfileAccountErasureHandlerTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private readonly PlatformActorId _actor = PlatformActorId.New();
    private readonly IPractitionerProfileRepository _profiles = Substitute.For<IPractitionerProfileRepository>();
    private readonly IPractitionerPhotoFiles _files = Substitute.For<IPractitionerPhotoFiles>();

    private static OutboxMessage Completed(PlatformActorId actor, PrivacyRequestType type) =>
        OutboxMessage.For(null, typeof(PrivacyRequestCompleted).FullName!, JsonSerializer.Serialize(new PrivacyRequestCompleted(actor, PrivacyRequestId.New(), type, "operator", At)), At);

    private PractitionerProfileAccountErasureHandler Handler() => new(
        new ServiceCollection()
            .AddSingleton(_profiles)
            .AddSingleton(_files)
            .AddSingleton(TimeProvider.System)
            .AddScoped<ErasePractitionerProfileHandler>()
            .BuildServiceProvider()
            .GetRequiredService<IServiceScopeFactory>(),
        NullLogger<PractitionerProfileAccountErasureHandler>.Instance);

    [Fact]
    public async Task AnAccountDeletion_ErasesTheProfileAndItsPhotos_ADataExportDoesNot()
    {
        var profile = PractitionerProfile.Create(_actor, "Олена Коваль");
        profile.AddGalleryItem(MediaRef.From($"p.{Guid.NewGuid():N}.{Guid.NewGuid():N}"));
        _profiles.FindByActorAsync(_actor, Arg.Any<CancellationToken>()).Returns(profile);

        await Handler().HandleAsync(Completed(_actor, PrivacyRequestType.DataExport), CancellationToken.None);
        Assert.False(profile.IsErased);

        await Handler().HandleAsync(Completed(_actor, PrivacyRequestType.AccountDeletion), CancellationToken.None);
        Assert.True(profile.IsErased);
        await _files.Received(1).DeleteAsync(Arg.Is<IReadOnlyCollection<MediaRef>>(p => p.Count == 1), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task AnUnreadableSignal_IsLoud()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Handler().HandleAsync(OutboxMessage.For(null, typeof(PrivacyRequestCompleted).FullName!, "{}", At), CancellationToken.None));
    }
}
