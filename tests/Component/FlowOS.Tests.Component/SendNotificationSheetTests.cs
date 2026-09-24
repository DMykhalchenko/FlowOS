using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.CRM;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Radzen;

namespace FlowOS.Tests.Component;

// #4012 — the fix for #4009 lives entirely in this component: a template that declares no correlation
// key of its own is sent with a synthesized `adhoc:<guid>` instead of string.Empty, because
// ux_notification_requests_inapp_correlation dedups InApp on (tenant, recipient, correlation_key,
// template_key) with NO status filter — "" is an ordinary value to a unique index, so a blank key
// collapses every later send of that template to that recipient into the first one's slot forever.
//
// The Notifications domain guard is covered both ways by NotificationRequestTests; what had zero
// coverage is the admin-facing half — the value this component PUTS in the field. It is asserted at the
// INotificationsAdminClient boundary, the last place the component's own decision is still visible.
//
// There is no «Надіслати» button in this component's markup to click: the send action is a DockKey the
// component registers on ShellDockState (component-canon §6b, law 1 — the detail-sheet family puts its
// acts on the always-present dock, never in an inline row). So the test invokes the key, which is the
// same callback the dock invokes.
public sealed class SendNotificationSheetTests : FlowOSTestContext
{
    private const string NoKeyTemplate = "telegram.schedule.no_slots";
    private const string KeyedTemplate = "telegram.booking.confirmed";

    private static readonly Guid Tenant = Guid.NewGuid();

    private static readonly ClientDto Client = new(
        Guid.NewGuid(), "Ада", "Лавлейс", "ada@example.com", null, "Active",
        GdprConsentGiven: true, IsErased: false);

    private readonly INotificationsAdminClient _notifications = Substitute.For<INotificationsAdminClient>();
    private readonly List<NotificationRequestInput> _requested = [];

    public SendNotificationSheetTests()
    {
        // FlowClientPicker → FlowEntityPicker → FlowDataGrid renders through Radzen.
        Services.AddRadzenComponents();

        var crm = Substitute.For<ICrmAdminClient>();
        crm.SearchClientsAsync(Arg.Any<TenantId>(), Arg.Any<string?>(), Arg.Any<int>(), Arg.Any<int>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult(new PagedResult<ClientDto>([Client], 1, 1, 10)));
        Services.AddSingleton(crm);

        // The base context registers a Null client that throws on RequestAsync — a sheet test brings its
        // own (last registration wins).
        _notifications
            .RequestAsync(Arg.Any<Guid>(), Arg.Do<NotificationRequestInput>(_requested.Add), Arg.Any<CancellationToken>())
            .Returns(call => Task.FromResult(NotificationsAdminResult<NotificationDto>.Success(
                new NotificationDto(
                    Guid.NewGuid(),
                    NotificationChannel.Telegram.ToString(),
                    call.Arg<NotificationRequestInput>().TemplateKey,
                    call.Arg<NotificationRequestInput>().RecipientRef,
                    call.Arg<NotificationRequestInput>().CorrelationKey,
                    "Pending",
                    DateTimeOffset.UtcNow))));
        Services.AddSingleton(_notifications);
    }

    // The #4009 symptom, at the boundary that carries it: an admin sends a no-key template and the
    // request must NOT go out with a blank correlation key. Fails against the pre-fix `string.Empty`.
    [Fact]
    public async Task SendingANoKeyTemplate_PassesANonEmptyCorrelationKey()
    {
        var cut = RenderSheet();
        SelectTemplate(cut, NoKeyTemplate);
        SelectClient(cut);

        await SendAsync(cut);

        var input = Assert.Single(_requested);
        Assert.False(
            string.IsNullOrWhiteSpace(input.CorrelationKey),
            $"a no-key template was sent with CorrelationKey '{input.CorrelationKey}'");
    }

    // Two sends of the same no-key template to the same recipient must not land on one dedup slot —
    // which is the defect itself, not a restatement of the assertion above: a constant would satisfy
    // "non-empty" and still collapse every send after the first.
    //
    // Both sends come from ONE sheet, and that is the whole strength of this test. Rendering a second
    // sheet instead measures "two sheets pick different keys", which a per-instance `readonly string`
    // field satisfies while every repeat send from a given sheet still shares one key — verified: that
    // mutation passed the two-sheet version of this test (#4012 review). A single ShellDockState is also
    // shared by the whole context and Enter() REPLACES rather than stacks, so with two live sheets the
    // dock key resolved below need not belong to the sheet the test thinks it is driving.
    [Fact]
    public async Task SendingTheSameNoKeyTemplateTwiceFromOneSheet_PassesADifferentCorrelationKeyEachTime()
    {
        var cut = RenderSheet();
        SelectTemplate(cut, NoKeyTemplate);
        SelectClient(cut);

        var send = SendKey();
        Assert.True(send.Enabled, "the send key is disabled — the form was not filled in");

        await cut.InvokeAsync(send.OnClick.InvokeAsync);
        // The success path deliberately does not RefreshDock: the parent closes the sheet on OnSent, so
        // the dock is left holding the busy key list from the send that just succeeded. Re-invoke the
        // same key the admin's first click used, rather than re-reading a dock nobody refreshed.
        await cut.InvokeAsync(send.OnClick.InvokeAsync);

        Assert.Equal(2, _requested.Count);
        Assert.NotEqual(_requested[0].CorrelationKey, _requested[1].CorrelationKey);
    }

    // The other half of the branch: a template that DOES declare a correlation key must carry the one
    // the admin typed, not a synthesized one — otherwise the fix would have broken every keyed template.
    [Fact]
    public async Task SendingAKeyedTemplate_PassesTheTypedCorrelationKey()
    {
        var cut = RenderSheet();
        SelectTemplate(cut, KeyedTemplate);
        cut.Find("input[name=send-correlation]").Change("booking-42");
        SelectClient(cut);

        await SendAsync(cut);

        var input = Assert.Single(_requested);
        Assert.Equal("booking-42", input.CorrelationKey);
    }

    // #5239 — opened from CrmClientDetail's «Написати» action: PresetClient locks the recipient the same
    // way RecordPaymentSheet's own PresetClient already does for «Оплата» (#4797), so the send goes
    // through with no picker interaction at all.
    [Fact]
    public async Task PresetClient_LocksTheRecipient_AndSendsWithoutAPicker()
    {
        var cut = RenderSheet(Client);
        SelectTemplate(cut, NoKeyTemplate);

        Assert.Empty(cut.FindComponents<FlowClientPicker>());
        Assert.Contains($"{Client.FirstName} {Client.LastName}", cut.Markup, StringComparison.Ordinal);

        await SendAsync(cut);

        var input = Assert.Single(_requested);
        Assert.Equal($"client:{Client.Id}", input.RecipientRef);
    }

    private IRenderedComponent<SendNotificationSheet> RenderSheet(ClientDto? presetClient = null)
        => Render<SendNotificationSheet>(parameters => parameters
            .Add(p => p.TenantId, Tenant)
            .Add(p => p.PresetClient, presetClient));

    // OptionPicker's Name is reserved for future EditContext wiring and never reaches the DOM (its own
    // spec) — the component itself is what carries it, so the two pickers on this page (channel,
    // template) are distinguished by their live Name parameter rather than a rendered attribute.
    private static void SelectTemplate(IRenderedComponent<SendNotificationSheet> cut, string templateKey)
    {
        var picker = cut.FindComponents<OptionPicker<string>>()
            .First(c => c.Instance.Name == "feed-notification-template");
        cut.InvokeAsync(() => picker.Instance.ValueChanged.InvokeAsync(templateKey));
    }

    // Drive the real picker rather than poking the component's field: search, then pick the result row.
    // #6184 — FlowClientPicker's results are now washi list-rows (.fep-result), not FlowDataGrid <tr>s.
    private static void SelectClient(IRenderedComponent<SendNotificationSheet> cut)
    {
        cut.FindAll("button").First(b => b.TextContent.Contains("Search", StringComparison.OrdinalIgnoreCase)).Click();
        cut.WaitForAssertion(() => Assert.Contains(Client.LastName, cut.Markup, StringComparison.Ordinal));
        var row = cut.FindAll(".fep-result").First(r => r.TextContent.Contains(Client.LastName, StringComparison.Ordinal));
        row.QuerySelector(".fep-result-btn")!.Click();
    }

    // On the renderer's dispatcher: ConfirmAsync calls StateHasChanged, which the dock does from the
    // dispatcher and a bare await from the test thread does not.
    private async Task SendAsync(IRenderedComponent<SendNotificationSheet> cut)
    {
        var send = SendKey();
        Assert.True(send.Enabled, "the send key is disabled — the form was not filled in");

        await cut.InvokeAsync(send.OnClick.InvokeAsync);
    }

    // Read off the ambient ShellDockState, which is safe only because each test keeps ONE sheet alive:
    // Enter() replaces the context rather than stacking, so two live sheets would leave this resolving
    // whichever entered last, with nothing failing to say so (#4012 review).
    private DockKey SendKey()
        => Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!, k => k.IconName == "send");
}
