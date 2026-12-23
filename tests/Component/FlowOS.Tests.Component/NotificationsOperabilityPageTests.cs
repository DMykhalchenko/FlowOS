// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.Modules.Notifications.Application.PlatformAdmin;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Web.Components.Pages.Platform.Notifications;
using FlowOS.Web.Platform;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// «Доставка · Сповіщення й черга» (board PlatformDelivery, DEC-305/306, #7559). What a screenshot cannot say: a below-Support caller is refused
/// before anything is read; the cards and the table each fail on their own; the keys stay inactive without a reason and on a row still being
/// retried; Support sees the facts but no reason row or keys; a pressed key sends the reason for THAT row and the list is read again.
/// </summary>
public sealed class NotificationsOperabilityPageTests : FlowOSTestContext
{
    private static readonly DateTimeOffset FailedAt = new(2099, 1, 5, 12, 31, 0, TimeSpan.Zero);

    private readonly FakeDeliveryClient _delivery = new();
    private readonly PlatformWeekPanelTests.FakeWeekClient _week = new();

    public NotificationsOperabilityPageTests()
    {
        Services.AddSingleton<IPlatformNotificationDeliveryClient>(_delivery);
        Services.AddSingleton<IPlatformWeekClient>(_week);
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, admin: true));
    }

    private static UndeliveredRowView Row(bool willRetry = false, string code = "telegram.bot_blocked", NotificationChannel channel = NotificationChannel.Telegram) =>
        new(Guid.NewGuid(), channel, "booking.reminder.upcoming", FailedAt, code, 3, willRetry, "••• 90 11", true, "Йога на Оболоні");

    [Fact]
    public void BelowSupport_IsRefused_AndNothingIsRead()
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: false, admin: false));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("nf-state", cut.Markup));
        Assert.Equal(0, _delivery.ListCalls);
        Assert.Equal(0, _delivery.WeekCalls);
    }

    [Fact]
    public void TheCards_ShowTheWeekPerChannel_AndTheSmsSum()
    {
        _delivery.Weeks = OperabilitySection<IReadOnlyList<ChannelWeek>>.Ok(
        [
            new ChannelWeek(NotificationChannel.Telegram, 640, 600, 40, "telegram.bot_blocked"),
            new ChannelWeek(NotificationChannel.WebPush, 0, 0, 0, null),
            new ChannelWeek(NotificationChannel.Email, 390, 388, 2, null),
        ]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(4, cut.FindAll(".nf-card").Count));
        var cards = cut.FindAll(".nf-card");
        Assert.Contains("1", cards[0].QuerySelector(".nf-card-num")!.TextContent);
        Assert.Contains("≈", cards[0].TextContent);
        Assert.Contains("640", cards[1].TextContent);
        Assert.NotNull(cards[1].QuerySelector(".nf-card-share"));
        // No traffic is no figure: a quiet channel shows its zero and no delivered share.
        Assert.Null(cards[2].QuerySelector(".nf-card-share"));
    }

    [Fact]
    public void AFailedCardsRead_IsUnknown_WhileTheTableStillDraws()
    {
        _delivery.Weeks = OperabilitySection<IReadOnlyList<ChannelWeek>>.Unknown();
        _delivery.Rows = OperabilitySection<IReadOnlyList<UndeliveredRowView>>.Ok([Row()]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".nf-card-unknown").Count));
        Assert.Single(cut.FindAll("button.nf-tr"));
    }

    [Fact]
    public void NoUndelivered_ShowsTheEmptyLine_NotNothing()
    {
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("nf-empty", cut.Markup));
    }

    [Fact]
    public void ARow_ShowsTheMaskedRecipient_AndNeverAMessageBody()
    {
        _delivery.Rows = OperabilitySection<IReadOnlyList<UndeliveredRowView>>.Ok([Row()]);

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("••• 90 11", cut.Find("button.nf-tr").TextContent));
        Assert.Contains("14:31", cut.Find("button.nf-tr").TextContent);
    }

    [Fact]
    public void WithoutAReason_TheKeyShowsTheError_AndWithOneTheRetrySendsItForThatRow()
    {
        var row = Row();
        _delivery.Rows = OperabilitySection<IReadOnlyList<UndeliveredRowView>>.Ok([row]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("button.nf-tr").Click());

        var keys = cut.FindAll(".nf-key");
        Assert.Equal(2, keys.Count);
        Assert.All(keys, k => Assert.False(k.HasAttribute("disabled")));
        cut.Find(".nf-key-primary").Click();
        Assert.Null(_delivery.LastAction);
        Assert.Single(cut.FindAll(".ffe"));

        cut.Find(".nf-reason-in").Input("Номер виправлено власником");
        cut.Find(".nf-key-primary").Click();

        cut.WaitForAssertion(() => Assert.Equal((row.Id, true, "Номер виправлено власником"), _delivery.LastAction));
        Assert.Equal(2, _delivery.ListCalls); // the list is read again after the action
        // The action closes the card; its confirmation must still be on screen (found live: it lived inside the closed card).
        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".nf-msg.ok")));
        Assert.Empty(cut.FindAll(".plc"));
    }

    [Fact]
    public void Discard_SendsTheReasonForThatRow()
    {
        var row = Row();
        _delivery.Rows = OperabilitySection<IReadOnlyList<UndeliveredRowView>>.Ok([row]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("button.nf-tr").Click());

        cut.Find(".nf-reason-in").Input("Скринька не існує");
        cut.FindAll(".nf-key")[1].Click();

        cut.WaitForAssertion(() => Assert.Equal((row.Id, false, "Скринька не існує"), _delivery.LastAction));
    }

    [Fact]
    public void ARowStillBeingRetried_KeepsTheKeysInactive_EvenWithAReason()
    {
        _delivery.Rows = OperabilitySection<IReadOnlyList<UndeliveredRowView>>.Ok([Row(willRetry: true)]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("button.nf-tr").Click());

        Assert.True(cut.Find(".nf-reason-in").HasAttribute("disabled"));
        Assert.All(cut.FindAll(".nf-key"), k => Assert.True(k.HasAttribute("disabled")));
    }

    // Tesseract's review of #11953: an actionable push row has lost its lines, so it can be discarded and never retried.
    [Fact]
    public void APushRow_CanBeDiscarded_ButNotRetried()
    {
        _delivery.Rows = OperabilitySection<IReadOnlyList<UndeliveredRowView>>.Ok([Row(channel: NotificationChannel.WebPush)]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("button.nf-tr").Click());

        cut.Find(".nf-reason-in").Input("Токен прострочено");

        Assert.True(cut.Find(".nf-key-primary").HasAttribute("disabled"));
        Assert.False(cut.FindAll(".nf-key")[1].HasAttribute("disabled"));
    }

    [Fact]
    public void AFailureThatIsNotARefusal_IsShownInWords_AndThePageStays()
    {
        _delivery.Rows = OperabilitySection<IReadOnlyList<UndeliveredRowView>>.Ok([Row()]);
        _delivery.Throw = new HttpRequestException("database down");
        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("button.nf-tr").Click());

        cut.Find(".nf-reason-in").Input("reason");
        cut.Find(".nf-key-primary").Click();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".nf-msg.err")));
        Assert.False(cut.Find(".nf-key-primary").HasAttribute("disabled"));
    }

    [Fact]
    public void ARefusal_IsShownInWords()
    {
        _delivery.Rows = OperabilitySection<IReadOnlyList<UndeliveredRowView>>.Ok([Row()]);
        _delivery.Result = NotificationActionResult.Fail("notification.duplicate_request");
        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("button.nf-tr").Click());

        cut.Find(".nf-reason-in").Input("reason");
        cut.Find(".nf-key-primary").Click();

        cut.WaitForAssertion(() => Assert.NotNull(cut.Find(".nf-msg.err")));
        Assert.DoesNotContain("notification.duplicate_request", cut.Find(".nf-msg.err").TextContent);
    }

    [Fact]
    public void Support_SeesTheFacts_ButNoReasonRowOrKeys()
    {
        Services.AddSingleton<IPlatformRoleGate>(new StubRoles(support: true, admin: false));
        _delivery.Rows = OperabilitySection<IReadOnlyList<UndeliveredRowView>>.Ok([Row()]);
        var cut = RenderPage();
        cut.WaitForAssertion(() => cut.Find("button.nf-tr").Click());

        Assert.NotEmpty(cut.FindAll(".nf-fact"));
        Assert.Empty(cut.FindAll(".nf-reason-in"));
        Assert.Empty(cut.FindAll(".nf-key"));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage() =>
        Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, AuthState())
            .AddChildContent<NotificationsOperabilityPage>());

    private static Task<AuthenticationState> AuthState() =>
        Task.FromResult(new AuthenticationState(
            new ClaimsPrincipal(new ClaimsIdentity([new Claim(ClaimTypes.NameIdentifier, Guid.NewGuid().ToString()), new Claim(ClaimTypes.Name, "danylo@example.com")], "test"))));

    private sealed class StubRoles(bool support, bool admin) : IPlatformRoleGate
    {
        public Task<bool> IsAtLeastSupportAsync(ClaimsPrincipal user) => Task.FromResult(support);
        public Task<bool> IsAtLeastOperatorAsync(ClaimsPrincipal user) => Task.FromResult(admin);
        public Task<bool> IsAtLeastAdminAsync(ClaimsPrincipal user) => Task.FromResult(admin);
    }

    private sealed class FakeDeliveryClient : IPlatformNotificationDeliveryClient
    {
        public OperabilitySection<IReadOnlyList<UndeliveredRowView>> Rows { get; set; } = OperabilitySection<IReadOnlyList<UndeliveredRowView>>.Ok([]);
        public OperabilitySection<IReadOnlyList<ChannelWeek>> Weeks { get; set; } = OperabilitySection<IReadOnlyList<ChannelWeek>>.Ok([]);
        public NotificationActionResult Result { get; set; } = NotificationActionResult.Ok();
        public Exception? Throw { get; set; }

        public int ListCalls { get; private set; }
        public int WeekCalls { get; private set; }
        public (Guid Id, bool Retry, string Reason)? LastAction { get; private set; }

        public Task<OperabilitySection<IReadOnlyList<UndeliveredRowView>>> ListUndeliveredAsync(ClaimsPrincipal caller, CancellationToken cancellationToken)
        {
            ListCalls++;
            return Task.FromResult(Rows);
        }

        public Task<OperabilitySection<IReadOnlyList<ChannelWeek>>> GetChannelWeekAsync(ClaimsPrincipal caller, CancellationToken cancellationToken)
        {
            WeekCalls++;
            return Task.FromResult(Weeks);
        }

        public Task<NotificationActionResult> RetryAsync(Guid notificationId, string reason, OperatorContext @operator, ClaimsPrincipal caller, CancellationToken cancellationToken)
        {
            LastAction = (notificationId, true, reason);
            return Throw is null ? Task.FromResult(Result) : Task.FromException<NotificationActionResult>(Throw);
        }

        public Task<NotificationActionResult> DiscardAsync(Guid notificationId, string reason, OperatorContext @operator, ClaimsPrincipal caller, CancellationToken cancellationToken)
        {
            LastAction = (notificationId, false, reason);
            return Task.FromResult(Result);
        }
    }
}
