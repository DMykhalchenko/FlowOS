using System.Security.Claims;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Notifications;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #2143 — self-service Сповіщення settings tab. "collaboration.invited" (#2325) is the only
// notification type wired end to end today, and only for the Teacher facet; every other role sees
// an honest empty state rather than the generic "under development" stub text.
public sealed class NotificationsSettingsBodyTests : FlowOSTestContext
{
    private readonly FakeNotificationsAdminClient _client = new();

    public NotificationsSettingsBodyTests()
    {
        Services.AddSingleton<INotificationsAdminClient>(_client);
    }

    [Fact]
    public void TeacherFacetHeld_NoExistingPreference_ShowsCollaborationInvitedRow_DefaultEnabled()
    {
        var cut = RenderFor(teacher: true);

        // The Telegram row (#2570) is the FIRST .asr now, so the preference row is the one that owns the
        // checkbox — selecting by position would silently assert against the wrong row.
        var row = cut.FindAll(".asr").Single(r => r.QuerySelector("input[type=checkbox]") is not null);
        Assert.Contains("Collaboration invites", row.TextContent);
        Assert.Contains("Email", row.TextContent);

        var checkbox = cut.Find("input[type=checkbox]");
        Assert.True(checkbox.HasAttribute("checked"));
    }

    [Fact]
    public void TeacherFacetHeld_ExistingDisabledPreference_RendersUnchecked()
    {
        _client.Preferences =
        [
            new NotificationPreferenceDto(Guid.NewGuid(), "actor:ignored", "collaboration.invited", "Email", false),
        ];

        var cut = RenderFor(teacher: true);

        var checkbox = cut.Find("input[type=checkbox]");
        Assert.False(checkbox.HasAttribute("checked"));
    }

    // #2658 — this test used to assert the CONTRADICTION, and that is why it survived: it demanded that the
    // page print «Поки немає налаштувань сповіщень» while the Telegram row was rendered directly above it.
    // An empty state under content is not an empty state; it is the page lying about itself, and a test that
    // requires the lie is worse than no test, because it defends it.
    //
    // The Telegram row is the surface's content (#2570 — WHERE a notification would go). So the surface is not
    // empty, and there is nothing to declare empty. What must still be absent for a non-teacher is a
    // configurable TYPE and its checkbox — which is the real claim, and the one kept here.
    //
    // (That the type list is empty for almost everyone is a genuine defect — exactly one preference exists,
    // teacher-only, on a channel with no sender. Filed as #2659; not papered over with a message.)
    [Fact]
    public void NonTeacherFacet_HasNoConfigurableType_AndDoesNotClaimThePageIsEmpty()
    {
        var cut = RenderFor(teacher: false);

        Assert.Empty(cut.FindAll("input[type=checkbox]"));
        Assert.Contains("Telegram", cut.Markup);
        Assert.DoesNotContain("No configurable notification types yet.", cut.Markup);
    }

    [Fact]
    public void TogglingCheckbox_CallsSetPreferenceAsync_WithActorScopedRecipientAndEmailChannel()
    {
        var actorId = Guid.NewGuid();
        var tenantId = Guid.NewGuid();
        var cut = RenderFor(teacher: true, actorId: actorId, tenantId: tenantId);

        var checkbox = cut.Find("input[type=checkbox]");
        checkbox.Change(false);

        Assert.Equal(tenantId, _client.LastSetTenantId);
        Assert.Equal($"actor:{actorId}", _client.LastSetRecipientId);
        Assert.Equal("collaboration.invited", _client.LastSetNotificationType);
        Assert.Equal(NotificationChannel.Email, _client.LastSetChannel);
        Assert.False(_client.LastSetIsEnabled);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFor(
        bool teacher, Guid? actorId = null, Guid? tenantId = null)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, "Someone"),
            new("platform_actor_id", (actorId ?? Guid.NewGuid()).ToString()),
            new("tenant_id", (tenantId ?? Guid.NewGuid()).ToString()),
        };
        if (teacher) claims.Add(new Claim(ClaimTypes.Role, FlowOSRoles.Teacher));

        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<NotificationsSettingsBody>());
    }

    private sealed class FakeNotificationsAdminClient : INotificationsAdminClient
    {
        public IReadOnlyList<NotificationPreferenceDto> Preferences { get; set; } = [];

        public Guid LastSetTenantId { get; private set; }
        public string LastSetRecipientId { get; private set; } = string.Empty;
        public string LastSetNotificationType { get; private set; } = string.Empty;
        public NotificationChannel LastSetChannel { get; private set; }
        public bool LastSetIsEnabled { get; private set; }

        public Task<IReadOnlyList<TenantNotificationView>> GetInWindowAsync(Guid tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => Task.FromResult<IReadOnlyList<TenantNotificationView>>([]);


        public Task<NotificationsAdminResult<IReadOnlyList<NotificationDto>>> GetPendingAsync(Guid tenantId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<NotificationsAdminResult<NotificationDto>> RequestAsync(Guid tenantId, NotificationRequestInput input, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>> GetPreferencesAsync(
            Guid tenantId, string recipientId, CancellationToken ct)
            => Task.FromResult(NotificationsAdminResult<IReadOnlyList<NotificationPreferenceDto>>.Success(Preferences));

        public Task<NotificationsAdminResult<NotificationPreferenceDto>> SetPreferenceAsync(
            Guid tenantId, string recipientId, string notificationType, NotificationChannel channel, bool isEnabled, CancellationToken ct)
        {
            LastSetTenantId = tenantId;
            LastSetRecipientId = recipientId;
            LastSetNotificationType = notificationType;
            LastSetChannel = channel;
            LastSetIsEnabled = isEnabled;

            var dto = new NotificationPreferenceDto(Guid.NewGuid(), recipientId, notificationType, channel.ToString(), isEnabled);
            return Task.FromResult(NotificationsAdminResult<NotificationPreferenceDto>.Success(dto));
        }

        public Task<NotificationsAdminResult<int>> GetUnreadCountAsync(Guid tenantId, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<NotificationsAdminResult<bool>> MarkAllReadAsync(Guid tenantId, CancellationToken ct)
            => throw new NotSupportedException();
    }
}
