using System.Security.Claims;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Notifications;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class PersonalNotificationsPageTests : FlowOSTestContext
{
    private readonly FakePersonalNotificationsClient _notificationsClient = new();

    public PersonalNotificationsPageTests()
    {
        Services.AddSingleton<IPersonalNotificationsClient>(_notificationsClient);
    }

    [Fact]
    public void Should_Render_Empty_State_When_No_Notifications()
    {
        var cut = RenderPage(Guid.NewGuid(), Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Contains("No notifications yet", cut.Markup));
    }

    [Fact]
    public void Should_Render_Only_The_Current_Actors_Own_Notifications()
    {
        var tenantId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        var otherActorId = Guid.NewGuid();

        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Email.ToString(), "booking.confirmed",
                $"actor:{actorId}", "booking:1", "Requested", DateTimeOffset.UtcNow, IsRead: false)
        ];
        _notificationsClient.NotificationsByActor[otherActorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Email.ToString(), "collaboration.invited",
                $"actor:{otherActorId}", "collaboration:1", "Requested", DateTimeOffset.UtcNow, IsRead: false)
        ];

        var cut = RenderPage(tenantId, actorId);

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Booking · Confirmed", cut.Markup);
            Assert.DoesNotContain("Collaboration · Invited", cut.Markup);
            Assert.Equal(actorId, _notificationsClient.LastActorId);
            Assert.Equal(tenantId, _notificationsClient.LastTenantId);
        });
    }

    [Fact]
    public void MarkAllRead_InvokesClient_AndReloads()
    {
        var tenantId = Guid.NewGuid();
        var actorId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                Guid.NewGuid(), NotificationChannel.Email.ToString(), "booking.confirmed",
                $"actor:{actorId}", "booking:1", "Requested", DateTimeOffset.UtcNow, IsRead: false)
        ];

        var cut = RenderPage(tenantId, actorId);
        cut.WaitForAssertion(() => Assert.Contains("Mark all read", cut.Markup));

        cut.Find("button.mn-mark-all").Click();

        cut.WaitForAssertion(() => Assert.True(_notificationsClient.MarkReadCalled));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(Guid tenantId, Guid actorId)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Student"),
            new Claim("tenant_id", tenantId.ToString()),
            new Claim("platform_actor_id", actorId.ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<FlowOS.Web.Components.Pages.Notifications.NotificationsPage>());
    }

    private sealed class FakePersonalNotificationsClient : IPersonalNotificationsClient
    {
        public Dictionary<Guid, IReadOnlyList<NotificationDto>> NotificationsByActor { get; } = [];
        public bool MarkReadCalled { get; private set; }
        public Guid? LastTenantId { get; private set; }
        public Guid? LastActorId { get; private set; }

        public Task<NotificationsAdminResult<IReadOnlyList<NotificationDto>>> GetMyNotificationsAsync(
            Guid tenantId, Guid actorId, CancellationToken cancellationToken)
        {
            LastTenantId = tenantId;
            LastActorId = actorId;
            NotificationsByActor.TryGetValue(actorId, out var notifications);

            return Task.FromResult(
                NotificationsAdminResult<IReadOnlyList<NotificationDto>>.Success(notifications ?? []));
        }

        public Task<NotificationsAdminResult<int>> GetMyUnreadCountAsync(
            Guid tenantId, Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult(NotificationsAdminResult<int>.Success(0));

        public Task<NotificationsAdminResult<bool>> MarkMyNotificationsReadAsync(
            Guid tenantId, Guid actorId, CancellationToken cancellationToken)
        {
            MarkReadCalled = true;
            return Task.FromResult(NotificationsAdminResult<bool>.Success(true));
        }
    }
}
