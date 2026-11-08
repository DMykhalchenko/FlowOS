using System.Security.Claims;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Notifications;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #2876 — first-run "next step" nudges. Two guarantees:
//  * the role→nudge-set resolver returns the right, in-order hints per facet, and every hint it can emit is
//    a registered nudge key with a real deep-link target (a nudge that named a dead route would be a hint
//    to nowhere);
//  * a nudge, delivered as a normal in-app notification, renders in the centre with its human label and
//    deep-links to the surface that COMPLETES its step — reusing the #2864 card exactly.
public sealed class FirstRunNudgesTests : FlowOSTestContext
{
    private readonly FakePersonalNotificationsClient _notificationsClient = new();

    public FirstRunNudgesTests()
    {
        Services.AddSingleton<IPersonalNotificationsClient>(_notificationsClient);
    }

    [Theory]
    [InlineData(AppFacet.Student, NudgeTemplateKeys.StudentCompleteProfile, NudgeTemplateKeys.StudentFindClass)]
    [InlineData(AppFacet.Teacher, NudgeTemplateKeys.TeacherSetDisciplines, NudgeTemplateKeys.TeacherCreateClass)]
    [InlineData(AppFacet.Host, NudgeTemplateKeys.HostCreateClass, NudgeTemplateKeys.HostInviteClients)]
    public void ForFacet_ReturnsThatRolesNudgeSet_InOrder(AppFacet facet, string first, string second)
    {
        var keys = FirstRunNudges.ForFacet(facet);

        Assert.Equal([first, second], keys);
    }

    // Every hint any facet can emit must be a registered nudge (so it is classified Operational/Low) AND
    // resolve to a real destination — a nudge card with no target is guidance the person cannot act on.
    [Fact]
    public void EveryEmittableNudge_IsRegistered_AndDeepLinks()
    {
        foreach (var facet in new[] { AppFacet.Student, AppFacet.Teacher, AppFacet.Host })
        {
            foreach (var key in FirstRunNudges.ForFacet(facet))
            {
                Assert.True(NudgeTemplateKeys.IsNudge(key));
                Assert.True(NotificationTaxonomy.IsRegistered(key));
                Assert.False(string.IsNullOrWhiteSpace(NotificationTarget.Resolve(key)));
            }
        }
    }

    [Theory]
    [InlineData(NudgeTemplateKeys.StudentCompleteProfile, "/me/account")]
    [InlineData(NudgeTemplateKeys.StudentFindClass, "/me/feed")]
    [InlineData(NudgeTemplateKeys.TeacherSetDisciplines, "/practitioner/settings/disciplines")]
    [InlineData(NudgeTemplateKeys.TeacherCreateClass, "/practitioner/events/new")]
    [InlineData(NudgeTemplateKeys.HostCreateClass, "/admin/schedule/new")]
    [InlineData(NudgeTemplateKeys.HostInviteClients, "/admin/crm/new")]
    public void NotificationTarget_ResolvesEachNudge_ToItsStepSurface(string key, string route)
    {
        Assert.Equal(route, NotificationTarget.Resolve(key));
    }

    // The centre renders a nudge like any other notification: its human label (never the raw dotted key),
    // and tapping it marks read + deep-links to the step surface. Mirrors the #2864 card contract.
    [Fact]
    public void AFirstRunNudge_RendersItsLabel_AndDeepLinksToItsStepSurface()
    {
        var actorId = Guid.NewGuid();
        var notificationId = Guid.NewGuid();
        _notificationsClient.NotificationsByActor[actorId] =
        [
            new NotificationDto(
                notificationId, NotificationChannel.InApp.ToString(), NudgeTemplateKeys.StudentFindClass,
                $"actor:{actorId}", "first-run", "Sent", DateTimeOffset.UtcNow, IsRead: false)
        ];

        var cut = RenderStudentPage(actorId);
        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Find your first class", cut.Markup); // human label, not the raw key
            Assert.DoesNotContain("nudge.student", cut.Markup);
        });

        // The detail opens as a sheet over the list (D52-E8): its swipe and focus modules complete here (the shared declaration leaves them hanging).
        foreach (var module in new[] { "sheet-swipe", "sheet-focus" })
        {
            var sheet = JSInterop.SetupModule($"./js/{module}.js?v={FlowOS.Web.AssetVersion.Current}");
            sheet.SetupVoid("attach", _ => true).SetVoidResult();
            sheet.SetupVoid("detach", _ => true).SetVoidResult();
        }

        var nav = Services.GetRequiredService<NavigationManager>();
        cut.Find("button.mn-card-open").Click();

        cut.WaitForAssertion(() => Assert.Contains(notificationId, _notificationsClient.MarkedOneIds));
        Assert.DoesNotContain("/me/feed", nav.Uri);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-testid=event-detail]")));

        cut.FindAll(".fpa-key").Last().Click();

        Assert.EndsWith("/me/feed", nav.Uri);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderStudentPage(Guid actorId)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Student"),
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
        public List<Guid> MarkedOneIds { get; } = [];

        public Task<NotificationsAdminResult<IReadOnlyList<NotificationDto>>> GetMyNotificationsAsync(
            Guid actorId, CancellationToken cancellationToken)
        {
            NotificationsByActor.TryGetValue(actorId, out var notifications);
            return Task.FromResult(
                NotificationsAdminResult<IReadOnlyList<NotificationDto>>.Success(notifications ?? []));
        }

        public Task<NotificationsAdminResult<int>> GetMyUnreadCountAsync(
            Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult(NotificationsAdminResult<int>.Success(0));

        public Task<NotificationsAdminResult<bool>> MarkMyNotificationsReadAsync(
            Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult(NotificationsAdminResult<bool>.Success(true));

        public Task<NotificationsAdminResult<bool>> MarkOneReadAsync(
            Guid actorId, Guid notificationId, CancellationToken cancellationToken)
        {
            MarkedOneIds.Add(notificationId);
            return Task.FromResult(NotificationsAdminResult<bool>.Success(true));
        }
    }
}
