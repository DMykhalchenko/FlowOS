using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Web.Attendance;
using FlowOS.Web.Platform;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7586 layer 4 — the hosts of the space are told in-app and by e-mail, each once; nobody to tell is a zero, not a success.
public sealed class FeedbackSpaceHandOverTests
{
    private static readonly Guid Space = Guid.Parse("5a5a5a5a-0000-4000-8000-0000000000aa");

    private readonly List<NotificationRequest> _requested = [];
    private readonly ITenantHostLister _hosts = Substitute.For<ITenantHostLister>();

    private FeedbackSpaceHandOver Sut()
    {
        var existing = new HashSet<string>(StringComparer.Ordinal);
        var notifications = Substitute.For<INotificationRepository>();
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var n = ci.ArgAt<NotificationRequest>(0);
                var accepted = existing.Add($"{n.TenantId}|{n.RecipientRef}|{n.CorrelationKey}|{n.Channel}|{n.TemplateKey}");
                if (accepted)
                    _requested.Add(n);
                return Task.FromResult(accepted);
            });

        var request = new RequestNotificationHandler(
            notifications,
            Substitute.For<INotificationPreferenceRepository>(),
            Substitute.For<IPlatformNotificationPreferenceRepository>(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        return new FeedbackSpaceHandOver(_hosts, request, NullLogger<FeedbackSpaceHandOver>.Instance);
    }

    private static FeedbackHandOverNotice Notice() =>
        new(Space, Guid.NewGuid(), 17, "Money was taken and there is no booking", "Оплата заняття", "7f3a91c2");

    [Fact]
    public async Task EveryHostOfTheSpace_IsToldInAppAndByEmail_WithTheNumberTheTextAndTheTraceId()
    {
        var hostA = PlatformActorId.New();
        var hostB = PlatformActorId.New();
        _hosts.ListHostActorsAsync(new TenantId(Space), Arg.Any<CancellationToken>()).Returns([hostA, hostB]);

        var reached = await Sut().DeliverAsync(Notice(), CancellationToken.None);

        Assert.Equal(2, reached);
        Assert.Equal(4, _requested.Count);
        Assert.All(_requested, n => Assert.Equal(FeedbackNotificationTemplateKeys.HandedOver, n.TemplateKey));
        Assert.Equal(2, _requested.Count(n => n.Channel == NotificationChannel.InApp));
        Assert.Equal(2, _requested.Count(n => n.Channel == NotificationChannel.Email));
        var parameters = _requested[0].Parameters;
        Assert.Equal("17", parameters["Number"]);
        Assert.Equal("Money was taken and there is no booking", parameters["Message"]);
        Assert.Equal("7f3a91c2", parameters["TraceId"]);
        // No contact travels: the parameter set has no key for one.
        Assert.DoesNotContain(parameters.Keys, k => k.Contains("Email") || k.Contains("Name") || k.Contains("Phone"));
    }

    [Fact]
    public async Task ASpaceWithNoHostAccount_ReachesNobody_AndRequestsNothing()
    {
        _hosts.ListHostActorsAsync(new TenantId(Space), Arg.Any<CancellationToken>()).Returns([]);

        var reached = await Sut().DeliverAsync(Notice(), CancellationToken.None);

        Assert.Equal(0, reached);
        Assert.Empty(_requested);
    }

    [Fact]
    public async Task ARepeatedHandOver_IsNotADuplicateToTheSameHost_AndStillCountsAsReached()
    {
        var host = PlatformActorId.New();
        _hosts.ListHostActorsAsync(new TenantId(Space), Arg.Any<CancellationToken>()).Returns([host]);
        var notice = Notice();
        var sut = Sut();

        await sut.DeliverAsync(notice, CancellationToken.None);
        var again = await sut.DeliverAsync(notice, CancellationToken.None);

        Assert.Equal(1, again);
        Assert.Equal(2, _requested.Count);
    }
}
