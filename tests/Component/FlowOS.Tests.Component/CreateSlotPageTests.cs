using FlowOS.BuildingBlocks.Domain.Online;
using System.Globalization;
using System.Security.Claims;
using AngleSharp.Dom;
using Bunit;
using Bunit.TestDoubles;
using NSubstitute;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Booking;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Scheduling;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.CRM;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Radzen;

namespace FlowOS.Tests.Component;

public sealed class CreateSlotPageTests : FlowOSTestContext
{
    private readonly FakeScheduleAdminClient _scheduleClient = new();
    private readonly RecordingSlotPlaceClient _placeClient = new();
    private readonly FakeBookingAdminClient _bookingClient = new();
    private readonly FakeCrmAdminClient _crmClient = new();
    private readonly FakePractitionerClient _practitionerClient = new();
    private readonly FakeStudioInstructorClient _instructorClient = new();
    private readonly RecordingHostPaymentClient _paymentClient = new();
    private readonly FakeQuotaClient _quotaClient = new();

    public CreateSlotPageTests()
    {
        BrowserCannotOrderFormFields();
        // FlowClientPicker → FlowEntityPicker → FlowDataGrid renders through Radzen.
        Services.AddRadzenComponents();
        Services.AddSingleton<IScheduleAdminClient>(_scheduleClient);
        Services.AddSingleton<ISlotPlaceClient>(_placeClient);
        Services.AddSingleton<IBookingAdminClient>(_bookingClient);
        Services.AddSingleton<ICrmAdminClient>(_crmClient);
        Services.AddSingleton<IPractitionerClient>(_practitionerClient);
        Services.AddSingleton<IStudioInstructorClient>(_instructorClient);
        Services.AddSingleton<IHostPaymentClient>(_paymentClient);
        Services.AddSingleton<FlowOS.Web.Scheduling.IOnlineWeekQuotaClient>(_quotaClient);
    }

    // #5606 — the draft key is create-mode only (OnSaveAsDraft is null in edit); the dock must carry
    // exactly the two edit keys (danger delete + confirm), no third DockKeyKind.Default key.
    [Fact]
    public void Should_Not_Show_SaveAsDraft_Action_On_Edit()
    {
        var id = Guid.NewGuid();
        var start = new DateTimeOffset(2026, 3, 1, 9, 0, 0, TimeSpan.Zero);
        _scheduleClient.SlotForEdit = new SlotEditDto(id, "Morning Flow", start, start.AddHours(1), 12, null, null, null, "Draft");

        var cut = RenderEditPage(id);
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() => Assert.Equal("Morning Flow", TitleValue(cut)));
        Assert.DoesNotContain(dock.Current!.Keys!, k => k.IconName == "draft");   // no «Чернетка» on an edit — the first key is now «Скасувати», the form's own way out (#9483)
    }

    [Fact]
    public void PageTitle_AnnouncesEdit_NotCreate_OnEditRoute()
    {
        var id = Guid.NewGuid();
        var start = new DateTimeOffset(2026, 3, 1, 9, 0, 0, TimeSpan.Zero);
        _scheduleClient.SlotForEdit = new SlotEditDto(id, "Morning Flow", start, start.AddHours(1), 12, null, null, null, "Draft");

        var cut = RenderEditPage(id);

        var titleMarkup = Render(cut.FindComponent<PageTitle>().Instance.ChildContent!).Markup;
        Assert.DoesNotContain("New event", titleMarkup);
        Assert.Contains("Edit Class", titleMarkup);
    }

    // ── #6608 — «Дублювати»: /admin/schedule/new?from=<SlotId> opens the CREATE form filled from an existing
    // class. It is a read only: nothing exists until Save, and the original's date is never reused.
    [Fact]
    public void CloneFrom_FillsTheForm_LeavesTheDateBlank_AndCreatesNothing()
    {
        var id = Guid.NewGuid();
        // Monday 2020-01-06, 18:30 Kyiv — long past, so any reuse of its date is unmistakable.
        var start = new DateTimeOffset(2020, 1, 6, 16, 30, 0, TimeSpan.Zero);
        _scheduleClient.SlotForEdit = new SlotEditDto(id, "Morning Flow", start, start.AddHours(1), 12, null, "Hatha", 25000,
            "Draft", "Old description", "https://cdn.example/cover.jpg");
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/admin/schedule/new?from={id}");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal("Morning Flow", TitleValue(cut)));
        Assert.Contains("copy · Morning Flow", cut.Find(".ctxbadge").TextContent);
        // The date opens BLANK (owner ruling 2026-09-30): the original's is never carried, and saving without
        // choosing one is refused by the field's own required-validation rather than creating anything.
        Assert.DoesNotContain("2020-01-06", cut.Markup);
        // …and the Дата control SAYS it is empty instead of drawing a date over the empty value.
        Assert.Equal("Select a date", cut.Find(".dtf-value").TextContent.Trim());
        cut.Find("form").Submit();
        cut.WaitForAssertion(() => Assert.Contains("Start time is required", cut.Markup));
        Assert.False(_scheduleClient.CreateCalled);
        // The cover image is never carried, and opening the link created nothing.
        Assert.DoesNotContain("cover.jpg", cut.Markup);
        Assert.False(_scheduleClient.CreateCalled);
    }

    [Fact]
    public void CloneFrom_AnUnknownOrForeignSlot_LeavesTheOrdinaryEmptyForm()
    {
        _scheduleClient.SlotForEdit = null;
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/admin/schedule/new?from={Guid.NewGuid()}");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".ctxbadge")));
        Assert.DoesNotContain("Morning Flow", cut.Markup);
        Assert.False(_scheduleClient.CreateCalled);
    }

    [Fact]
    public void CloneFrom_ASeriesMember_IsOfferedAsASingleClass()
    {
        var id = Guid.NewGuid();
        var start = new DateTimeOffset(2020, 1, 6, 16, 30, 0, TimeSpan.Zero);
        _scheduleClient.SlotForEdit = new SlotEditDto(id, "Morning Flow", start, start.AddHours(1), 12, null, "Hatha", null,
            "Draft", EventType: "Series");
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/admin/schedule/new?from={id}");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal("Morning Flow", TitleValue(cut)));
        // A series' recurrence belongs to the series, not to one occurrence: no recurrence block on the clone.
        Assert.Empty(cut.FindAll("[name=series-count]"));
    }

    [Fact]
    public void PageTitle_AnnouncesCreate_OnCreateRoute()
    {
        var cut = RenderPage();

        var titleMarkup = Render(cut.FindComponent<PageTitle>().Instance.ChildContent!).Markup;
        Assert.Contains("New event", titleMarkup);
    }

    // #5871 — the reported defect: the list used to read the ACTING USER's own profile, so an admin
    // scheduling on behalf of a roster of instructors saw the admin's own (often irrelevant) disciplines
    // even with no instructor chosen yet. With nobody selected the list must show the full taxonomy,
    // never the current actor's own profile.
    [Fact]
    public void Discipline_Dropdown_Shows_Full_Taxonomy_Before_An_Instructor_Is_Chosen_Even_When_The_Acting_User_Has_A_Profile()
    {
        _practitionerClient.OwnProfile = new PractitionerProfileDto(
            Guid.NewGuid(), Guid.NewGuid(), "Staff", "staff", "Active",
            [new DisciplineDto("Hatha", "Yoga", "Earth")], [], null, null, DateTimeOffset.UtcNow);

        var cut = RenderPageWithActor();

        Assert.Contains("Ashtanga Mysore", cut.Markup);
        Assert.DoesNotContain("Hatha", cut.Markup);
    }

    // Renders the create page as a host whose principal carries the platform_actor_id claim — used by
    // the CreatedByActorId-threading tests below, not by Дисципліна any more (#5871 moved that to the
    // selected instructor's own profile). Mirrors the existing claim helpers.
    // #5357 — actorId/type are optional so the ownership-threading tests below can pin a known actor and
    // reach the series path, without disturbing the two existing callers that only need "some actor".
    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPageWithActor(Guid? actorId = null, string? type = null, string? url = null)
    {
        UseRealAuthorization();
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(url ?? (type is null ? "/admin/schedule/new" : $"/admin/schedule/new?type={type}"));
        ViewAs(AppFacet.Host);
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Host"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim(ClaimTypes.Role, FlowOSRoles.Teacher),
            new Claim("tenant_id", _tenantId.ToString()),
            new Claim("platform_actor_id", (actorId ?? Guid.NewGuid()).ToString())
        ], "test"));
        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<CreateSlotPage>());
    }

    [Fact]
    public void Hides_TrialNoPriceNote_When_TrialPolicyDisabled()
    {
        // Default fake (FlowOSTestContext's NullPaymentProviderConnectionsClient) reports the policy
        // Disabled — this is the ordinary studio that never opted in, and must see nothing about it.
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains(cut.FindAll(".op-label"), l => l.TextContent.Contains("Discipline")));
        Assert.DoesNotContain("trial policy is enabled", cut.Markup);
    }

    // #5571 review (flowos-devops) — a failed payments read is UNKNOWN, not "confirmed no rail". Before
    // `_payContextFailed`, a thrown read left `_payProviderConnected` at its default (false) and fell
    // through to render exactly the same note a VERIFIED absence would — telling the host their rail is
    // missing when the honest answer is "could not check". Both notes must stay silent here.
    [Fact]
    public void BothPrepayNotes_StaySilent_WhenThePaymentsReadFails()
    {
        Services.AddSingleton<IPaymentProviderConnectionsClient>(new ThrowingPaymentsClient());

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains(cut.FindAll(".op-label"), l => l.TextContent.Contains("Discipline")));
        Assert.DoesNotContain("no payment provider connected", cut.Markup);
        Assert.DoesNotContain("online prepayment will not be offered", cut.Markup);
    }

    // ── #6766 — «Індивідуальне»: one seat, at most one named participant, a prefill from the URL.

    [Fact]
    public void Student_Prefill_Of_An_Unknown_Client_Adds_Nobody()
    {
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"/admin/schedule/new?type=individual&student={Guid.NewGuid()}");

        var cut = RenderPage();

        Assert.Empty(cut.FindAll(".fp-row"));
    }

    // ── #3416: the settlement marker ────────────────────────────────────────────────────────────────
    // A host-added participant used to become a confirmed booking with NO settlement row of any kind,
    // which reads exactly like an abandoned checkout — so a comped student was offered a full online
    // charge. These ask the question the pay key asks (is there a settlement against THIS booking's
    // order?), not merely what the row looks like.

    // ── Form variants (#2171) ────────────────────────────────────────────

    // ── Edit mode (#2173) ────────────────────────────────────────────────

    [Fact]
    public void Edit_PreFills_TitleAndCapacity_FromLoadedSlot()
    {
        var id = Guid.NewGuid();
        var start = new DateTimeOffset(2026, 3, 1, 9, 0, 0, TimeSpan.Zero);
        _scheduleClient.SlotForEdit = new SlotEditDto(id, "Morning Flow", start, start.AddHours(1), 12, null, null, null, "Draft");

        var cut = RenderEditPage(id);

        cut.WaitForAssertion(() => Assert.Equal("Morning Flow", TitleValue(cut)));
        // #5606 — capacity is read-only on load (seeded into the override, per LoadForEditAsync), shown
        // as the stepper's own value text (TS-001, #5844 follow-up) rather than an editable field's
        // value attribute.
        Assert.Equal("12", CapacityValue(cut));
    }

    // ── #5606: Місткість is read from the selected hall, with a narrow capped override ─────────────



    [Fact]
    public void Edit_PreFills_PriceUah_FromKopecks()
    {
        var id = Guid.NewGuid();
        var start = new DateTimeOffset(2026, 3, 1, 9, 0, 0, TimeSpan.Zero);
        _scheduleClient.SlotForEdit = new SlotEditDto(id, "Morning Flow", start, start.AddHours(1), 12, null, "Yin", 25050, "Draft");

        var cut = RenderEditPage(id);

        // 25050 kopecks → 250.5 UAH (decimal division drops the trailing zero); round-trips back to 25050.
        cut.WaitForAssertion(() =>
            Assert.Equal("250.5", cut.Find("input[name=slot-price]").GetAttribute("value")));
    }

    [Fact]
    public void Edit_PreFills_Description_FromLoadedSlot()
    {
        var id = Guid.NewGuid();
        var start = new DateTimeOffset(2026, 3, 1, 9, 0, 0, TimeSpan.Zero);
        _scheduleClient.SlotForEdit = new SlotEditDto(id, "Morning Flow", start, start.AddHours(1), 12, null, null, null, "Draft", "A gentle morning practice.");

        var cut = RenderEditPage(id);

        // #5844 — no cover on this loaded slot, so Оформлення's edit-mode default-open condition
        // (_appearanceExpanded) is false here; expand it explicitly to reach the textarea inside.
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.fac-head")));
        ExpandAccordion(cut, "Appearance");
        cut.WaitForAssertion(() =>
            Assert.Equal("A gentle morning practice.", cut.Find("textarea[name=slot-description]").TextContent));
    }

    // #3750 — the SHAPE of this test is the point, and it is not "19:00 is stored as 16:00Z".
    //
    // The create path is correct and has been since #3058, so an end-to-end assertion about a typed time
    // passes both before and after the fix — it walks straight past the defect. What was broken is
    // reading an EXISTING instant back into the form: the prefill wrote raw UTC into a field that the
    // save path parses as studio wall-clock, so every save silently subtracted the zone offset, again
    // and again. The only formulation that catches an asymmetry between a read and a write is to do
    // both and compare: load, save WITHOUT TOUCHING A SINGLE FIELD, and require the instant to survive.
    [Fact]
    public void Edit_SaveWithoutChangingAnything_DoesNotMoveTheClass()
    {
        var id = Guid.NewGuid();
        // Summer, so Kyiv is +03:00 and a mislabelled instant moves by a visible three hours. A winter
        // date would still fail, by two — but this is the offset the live report measured (#3750).
        var start = new DateTimeOffset(2026, 8, 5, 16, 0, 0, TimeSpan.Zero);
        _scheduleClient.SlotForEdit = new SlotEditDto(id, "Morning Flow", start, start.AddHours(1), 12, null, null, null, "Draft");

        var cut = RenderEditPage(id);
        cut.WaitForAssertion(() => Assert.Equal("Morning Flow", TitleValue(cut)));

        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.True(_scheduleClient.UpdateCalled);
        Assert.Equal(start, _scheduleClient.LastUpdateStartUtc);
        Assert.Equal(start.AddHours(1), _scheduleClient.LastUpdateEndUtc);
    }

    // The half that separates "it moved once" from "it moves every time". The defect is cumulative —
    // each open-and-save subtracts the offset again — so a single round trip cannot tell a one-off
    // conversion mistake from a ratchet, and the ratchet is what makes this S2: a class edited three
    // times is nine hours from where the host put it, with no error and no trace.
    [Fact]
    public void Edit_SavingTwiceInARow_DoesNotMoveTheClassTwice()
    {
        var id = Guid.NewGuid();
        var start = new DateTimeOffset(2026, 8, 5, 16, 0, 0, TimeSpan.Zero);
        _scheduleClient.SlotForEdit = new SlotEditDto(id, "Morning Flow", start, start.AddHours(1), 12, null, null, null, "Draft");

        var cut = RenderEditPage(id);
        cut.WaitForAssertion(() => Assert.Equal("Morning Flow", TitleValue(cut)));

        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();
        var afterFirstSave = _scheduleClient.LastUpdateStartUtc;

        // Re-open the form on what the first save produced — which is what the host's second edit does.
        _scheduleClient.SlotForEdit = new SlotEditDto(id, "Morning Flow", afterFirstSave, afterFirstSave.AddHours(1), 12, null, null, null, "Draft");
        var second = RenderEditPage(id);
        second.WaitForAssertion(() => Assert.Equal("Morning Flow", TitleValue(second)));

        SelectDiscipline(second);
        SelectSpace(second);
        SelectInstructor(second);
        second.Find("form").Submit();

        Assert.Equal(start, afterFirstSave);
        Assert.Equal(start, _scheduleClient.LastUpdateStartUtc);
    }

    [Fact]
    public void Edit_Save_Calls_UpdateSlot_WithEditedFields()
    {
        var id = Guid.NewGuid();
        var start = new DateTimeOffset(2026, 3, 1, 9, 0, 0, TimeSpan.Zero);
        _scheduleClient.SlotForEdit = new SlotEditDto(id, "Morning Flow", start, start.AddHours(1), 12, null, null, null, "Draft");

        var cut = RenderEditPage(id);
        cut.WaitForAssertion(() => Assert.Equal("Morning Flow", TitleValue(cut)));

        SetTitle(cut, "Evening Flow");
        SetCapacityOverride(cut, "8");
        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.True(_scheduleClient.UpdateCalled);
        Assert.False(_scheduleClient.CreateCalled);
        Assert.Equal(id, _scheduleClient.LastUpdateSlotId);
        Assert.Equal("Evening Flow", _scheduleClient.LastUpdateTitle);
        Assert.Equal(8, _scheduleClient.LastUpdateCapacity);
    }

    // ── #8251 (board EditOverviewFeed) — the feed switch inside «Змінити»: read from the class, sent by «Зберегти» only when it changed, for THIS class.
    [Fact]
    public void Edit_ShowsTheFeedSwitch_AsTheClassHasIt()
    {
        var id = Guid.NewGuid();
        var start = new DateTimeOffset(2026, 3, 1, 9, 0, 0, TimeSpan.Zero);
        _scheduleClient.SlotForEdit = new SlotEditDto(id, "Morning Flow", start, start.AddHours(1), 12, null, null, null, "BookingOpen", IncludeInPublicFeed: false);

        var cut = RenderEditPage(id);

        cut.WaitForAssertion(() => Assert.Equal("Morning Flow", TitleValue(cut)));
        Assert.Equal("false", cut.Find("button[role='switch']").GetAttribute("aria-checked"));
        Assert.Contains("Show in the space's feed", cut.Markup);
    }

    [Fact]
    public void Edit_SwitchingTheFeedOff_AndSaving_SendsItForThatClass()
    {
        var id = Guid.NewGuid();
        var start = new DateTimeOffset(2026, 3, 1, 9, 0, 0, TimeSpan.Zero);
        _scheduleClient.SlotForEdit = new SlotEditDto(id, "Morning Flow", start, start.AddHours(1), 12, null, null, null, "BookingOpen");
        var cut = RenderEditPage(id);
        cut.WaitForAssertion(() => Assert.Equal("Morning Flow", TitleValue(cut)));
        Assert.Equal("true", cut.Find("button[role='switch']").GetAttribute("aria-checked"));

        cut.Find("button[role='switch']").Click();
        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.True(_scheduleClient.UpdateCalled);
        Assert.Equal([(id, false)], _scheduleClient.FeedCalls);
    }

    [Fact]
    public void Edit_Save_WithoutTouchingTheFeedSwitch_SendsNoFeedChange()
    {
        var id = Guid.NewGuid();
        var start = new DateTimeOffset(2026, 3, 1, 9, 0, 0, TimeSpan.Zero);
        _scheduleClient.SlotForEdit = new SlotEditDto(id, "Morning Flow", start, start.AddHours(1), 12, null, null, null, "BookingOpen");
        var cut = RenderEditPage(id);
        cut.WaitForAssertion(() => Assert.Equal("Morning Flow", TitleValue(cut)));

        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.True(_scheduleClient.UpdateCalled);
        Assert.Empty(_scheduleClient.FeedCalls);
    }

    [Fact]
    public async Task Edit_DeleteKey_Confirm_Calls_CancelSlot()
    {
        var id = Guid.NewGuid();
        // #3230 — «Скасувати подію» is offered only for a class still ahead (ScheduleSlot.Cancel refuses a
        // started one), so the cancel mechanic is exercised on a FUTURE slot; a past slot has no delete key.
        var start = DateTimeOffset.UtcNow.AddDays(7);
        _scheduleClient.SlotForEdit = new SlotEditDto(id, "Morning Flow", start, start.AddHours(1), 12, null, null, null, "Draft");

        var cut = RenderEditPage(id);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));

        // The dock danger key opens the two-step confirm; the confirm button performs the cancel.
        var danger = dock.Current!.Keys!.First(k => k.Kind == DockKeyKind.Danger);
        await cut.InvokeAsync(() => danger.OnClick.InvokeAsync());

        Assert.False(_scheduleClient.CancelCalled);   // first press only opens the confirm

        cut.FindAll("button").First(b => b.TextContent.Contains("Confirm", StringComparison.OrdinalIgnoreCase)).Click();

        Assert.True(_scheduleClient.CancelCalled);
        Assert.Equal(id, _scheduleClient.LastCancelSlotId);
    }

    // #2763 — a Teacher with an onboarded space may create a single one-off class. Uses a REAL policy
    // evaluator (not FlowOSTestContext's always-succeeds stub) so this actually proves the
    // PractitionerOrHost gate, mirroring ClientPermissionCheckTests's rationale.
    [Fact]
    public void Teacher_WithASpace_CanReachTheClassForm()
    {
        UseRealAuthorization();
        var cut = RenderPageAs(FlowOSRoles.Teacher);

        Assert.Contains(cut.FindAll(".op-label"), l => l.TextContent.Contains("Discipline"));   // throws if the Forbidden/onboarding gate rendered instead
    }

    // #6313 — the create form opened with two always-on `.cs-mismatch` info notes (#6272) that restated
    // what its own fields already say. `.cs-mismatch` stays reserved for the conditional mismatch notes
    // (space mismatch, free-class prepay, trial-no-price), none of which applies to a fresh form.
    [Theory]
    [InlineData(FlowOSRoles.Teacher)]
    [InlineData(FlowOSRoles.Host)]
    public void CreateForm_RendersNoInfoNote_OnFirstRender(string role)
    {
        UseRealAuthorization();
        var cut = RenderPageAs(role);

        cut.WaitForAssertion(() => Assert.Contains(cut.FindAll(".op-label"), l => l.TextContent.Contains("Discipline")));
        Assert.Empty(cut.FindAll(".cs-mismatch"));
    }

    // #2763 — series/masterclass stay Host-only: a Teacher hand-typing ?type=series must be coerced
    // back onto the single-slot form rather than served the recurrence section.
    [Fact]
    public void Teacher_RequestingSeriesType_IsCoercedToClass()
    {
        UseRealAuthorization();
        var cut = RenderPageAs(FlowOSRoles.Teacher, type: "series");

        Assert.DoesNotContain("series-count", cut.Markup);
        Assert.DoesNotContain("series-until", cut.Markup);
    }

    // #2763 — a Teacher with zero halls in the tenant has nowhere to place a class; the form must not
    // render at all until they onboard a space.
    [Fact]
    public void Teacher_WithNoSpace_SeesOnboardingGate_NotTheForm()
    {
        UseRealAuthorization();
        _scheduleClient.NoHalls = true;

        var cut = RenderPageAs(FlowOSRoles.Teacher);

        // #5606 — the retired «Назва» field is no longer a valid absence signal (the panel header
        // always renders regardless of body state); Дисципліна only renders in the Ready-state form.
        Assert.DoesNotContain(cut.FindAll(".op-label"), l => l.TextContent.Contains("Discipline"));
        cut.WaitForAssertion(() => Assert.Contains("/practitioner/venues/new", cut.Markup));
    }

    // #2763 — the same tenant with zero halls never gates a Host: every studio is seeded with a space
    // at onboarding, so this path exists only for a Teacher facet.
    [Fact]
    public void Host_WithNoHallsInFakeSetup_StillReachesTheForm()
    {
        UseRealAuthorization();
        _scheduleClient.NoHalls = true;

        var cut = RenderPage();

        Assert.Contains(cut.FindAll(".op-label"), l => l.TextContent.Contains("Discipline"));
    }

    private void UseRealAuthorization()
    {
        Services.RemoveAll<IAuthorizationService>();
        Services.AddAuthorizationCore(options =>
        {
            options.AddPolicy(AuthorizationPolicies.StudioStaff, p =>
            {
                p.RequireAuthenticatedUser();
                p.RequireRole(FlowOSRoles.Host);
            });
            options.AddPolicy(AuthorizationPolicies.PractitionerOrHost, p =>
            {
                p.RequireAuthenticatedUser();
                p.RequireRole(FlowOSRoles.Teacher, FlowOSRoles.Host);
            });
        });
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPageAs(string role, string? type = null)
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(type is null ? "/admin/schedule/new" : $"/admin/schedule/new?type={type}");

        // D52-N1 / #9332 — the page gates series/masterclass on HOLDING Host: render the person holding only the role under test.
        ViewAs(role switch
        {
            var r when r == FlowOSRoles.Host => AppFacet.Host,
            var r when r == FlowOSRoles.Teacher => AppFacet.Teacher,
            _ => AppFacet.Student,
        });

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Teacher"),
            new Claim(ClaimTypes.Role, role),
            new Claim("tenant_id", _tenantId.ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateSlotPage>());
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderEditPage(Guid slotId)
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo($"/admin/schedule/{slotId}/edit");

        // Edit renders as a Host (#2778): wear the Host hat so the active-facet gate grants host powers.
        ViewAs(AppFacet.Host);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Admin"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim("tenant_id", _tenantId.ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateSlotPage>(child => child.Add(p => p.SlotId, slotId)));
    }

    [Fact]
    public void EventWizardFlag_On_ACreateShowsTheWizard_NotTheFlatForm()
    {
        var cut = RenderPage();

        Assert.NotEmpty(cut.FindAll(".wiz"));
        Assert.Empty(cut.FindAll("form"));
    }

    // #8461 — «Дублювати» stays on the flat form (the spec's «a path that works»): the wizard has no clone seed, so with the flag on a clone opened an EMPTY wizard.
    [Fact]
    public void EventWizardFlag_On_ACloneKeepsTheFlatForm_FilledFromTheSource()
    {
        var id = Guid.NewGuid();
        var start = new DateTimeOffset(2020, 1, 6, 16, 30, 0, TimeSpan.Zero);
        _scheduleClient.SlotForEdit = new SlotEditDto(id, "Morning Flow", start, start.AddHours(1), 12, null, "Hatha", 25000, "Draft");
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/admin/schedule/new?from={id}");

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Equal("Morning Flow", TitleValue(cut)));
        Assert.Empty(cut.FindAll(".wiz"));
    }

    // #9040 — a copy of a class the wizard can hold opens in the wizard, like a new class, with the class's settings carried over; it is a CREATE (a draft key, no «Change class»).
    [Fact]
    public void EventWizardFlag_On_ACloneOfAHallClass_OpensTheWizardAsANewClass_WithTheFieldsCarriedOver()
    {
        var id = Guid.NewGuid();
        _scheduleClient.SlotForEdit = EditableSlot(id, FakeScheduleAdminClient.DefaultSpaceId);
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/admin/schedule/new?from={id}");

        var cut = RenderPage();
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".wiz")));
        Assert.Empty(cut.FindAll("form"));
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "draft");
        Assert.Contains("Ранкова хатха", cut.Markup);
        Assert.NotEqual("Change class", cut.Find(".wiz-eyebrow").TextContent.Trim());
    }

    // #9040 — the edit's «Дублювати заняття» moves from /admin/schedule/{id}/edit to /new?from= WITHOUT a new component: what the edit loaded must not answer for the copy, which opened as
    // «Зміна заняття» on the original's own day.
    [Fact]
    public void EventWizardFlag_On_FromAnEditsDuplicate_TheCopyOpensAsANewClass_NotAsTheEdit()
    {
        var id = Guid.NewGuid();
        _scheduleClient.SlotForEdit = EditableSlot(id, FakeScheduleAdminClient.DefaultSpaceId);

        var cut = RenderEditPage(id);
        cut.WaitForAssertion(() => Assert.StartsWith("Change class", cut.Find(".wiz-eyebrow").TextContent.Trim()));

        Services.GetRequiredService<NavigationManager>().NavigateTo($"/admin/schedule/new?from={id}");
        cut.FindComponent<CreateSlotPage>().Render(ps => ps.Add(p => p.SlotId, Guid.Empty));

        cut.WaitForAssertion(() => Assert.NotEqual("Change class", cut.Find(".wiz-eyebrow").TextContent.Trim()));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.IconName == "draft"));
    }

    // #9204 (boards EditOverviewDraft, ConfirmDeleteDraft) — a DRAFT's overview offers «Видалити чернетку» and not the note about notifying the booked; the confirmation takes the wizard's place, «Назад»
    // brings the overview back, and a yes deletes through the client (the tenant is the studio's door) and returns to the schedule.
    [Fact]
    public async Task EventWizardFlag_On_AnEditOfADraft_OffersDeletion_AsAConfirmationStep_ThatDeletesWithoutAReason()
    {
        var id = Guid.NewGuid();
        _scheduleClient.SlotForEdit = EditableSlot(id, FakeScheduleAdminClient.DefaultSpaceId, status: "Draft");

        var cut = RenderEditPage(id);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".edd")));
        Assert.Empty(cut.FindAll(".wzr-note"));

        cut.Find(".edd").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fcs")));
        Assert.NotEmpty(cut.FindAll(".wiz"));
        Assert.Empty(cut.FindAll(".fcs-required"));
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Role == DockRoles.Confirm));

        await cut.InvokeAsync(dock.Current!.Keys!.Single(k => k.Role == DockRoles.Back).OnClick.InvokeAsync);
        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".fcs")));
        Assert.Empty(_scheduleClient.DeletedDrafts);

        cut.Find(".edd").Click();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current!.Keys!, k => k.Role == DockRoles.Confirm));
        await cut.InvokeAsync(dock.Current!.Keys!.Single(k => k.Role == DockRoles.Confirm).OnClick.InvokeAsync);

        cut.WaitForAssertion(() => Assert.Single(_scheduleClient.DeletedDrafts));
        var deleted = _scheduleClient.DeletedDrafts.Single();
        Assert.Equal(id, deleted.Slot);
        Assert.NotNull(deleted.Tenant);
        Assert.Null(deleted.Actor);
        Assert.EndsWith("/admin/schedule", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void EventWizardFlag_On_AnEditOfAnOpenedClass_OffersNoDeletion_AndKeepsItsNote()
    {
        var id = Guid.NewGuid();
        _scheduleClient.SlotForEdit = EditableSlot(id, FakeScheduleAdminClient.DefaultSpaceId);

        var cut = RenderEditPage(id);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".wzr-note")));
        Assert.Empty(cut.FindAll(".edd"));
    }

    // ── #11720: «Дублювати» of a teacher's own class in a rented hall opens in the wizard as her own class ──

    private static SlotEditDto OwnRentedSlot(Guid id, Guid studio, Guid hall) =>
        EditableSlot(id, hall: null, start: new DateTimeOffset(2020, 1, 6, 16, 30, 0, TimeSpan.Zero)) with { Location = "Камерний зал", RentedStudioId = studio, RentedHallId = hall };

    private EventWizardHost OpenOwnClone(Guid actor, Guid id, Guid leasedStudio, Guid leasedHall)
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate(
            ));
        Services.AddSingleton<FlowOS.Web.Leasing.IHostLeaseClient>(new FixedHostLeaseClient(leasedStudio, actor, leasedHall, "Камерний зал", "Йога-лофт «Тиша»"));
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/admin/schedule/new?from={id}");

        var cut = RenderPage(actorId: actor);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".wiz")));
        return cut.FindComponent<EventWizardHost>().Instance;
    }

    [Fact]
    public void EventWizardSelf_ACloneOfAnOwnClassInARentedHall_OpensTheWizardAsHerOwnClass_WithTheCoveringRentalChosen()
    {
        var actor = Guid.NewGuid();
        var studio = Guid.NewGuid();
        var hall = Guid.NewGuid();
        var id = Guid.NewGuid();
        _scheduleClient.VenuelessSlotForEdit = OwnRentedSlot(id, studio, hall);

        var host = OpenOwnClone(actor, id, studio, hall);

        Assert.True(host.Resume!.IsSelf);
        Assert.False(host.Resume.IsEditing);
        Assert.Equal((studio, hall), (host.Resume.RentalStudioId, host.Resume.RentalHallId));
        Assert.Equal("Ранкова хатха", host.Resume.Title);
    }

    [Fact]
    public void EventWizardSelf_ACloneOfAnOwnClassInARentedHall_WhenNoRentalCoversIt_LeavesTheHallToBeChosen()
    {
        var actor = Guid.NewGuid();
        var studio = Guid.NewGuid();
        var id = Guid.NewGuid();
        _scheduleClient.VenuelessSlotForEdit = OwnRentedSlot(id, studio, Guid.NewGuid());

        var host = OpenOwnClone(actor, id, studio, leasedHall: Guid.NewGuid());    // the person now rents ANOTHER hall

        Assert.True(host.Resume!.IsSelf);
        Assert.Null(host.Resume.RentalHallId);
    }

    // The tenant-scoped read finds nothing, the person-scoped one finds nothing either: the id is not hers, and the ordinary form with its message stays — never somebody else's class.
    [Fact]
    public void EventWizardSelf_ACloneOfAnIdThatIsNotHers_KeepsTheOrdinaryForm()
    {
        var actor = Guid.NewGuid();
        WizardSelfOn();
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/admin/schedule/new?from={Guid.NewGuid()}");

        var cut = RenderPage(actorId: actor);

        cut.WaitForAssertion(() => Assert.Equal(1, _scheduleClient.VenuelessReads));
        Assert.Empty(cut.FindAll(".wiz"));
    }

    // A personal class with only an address keeps the form it had: this layer is about the rented hall.
    [Fact]
    public void EventWizardSelf_ACloneOfAnOwnClassAtAnAddress_KeepsTheOrdinaryForm()
    {
        var actor = Guid.NewGuid();
        var id = Guid.NewGuid();
        _scheduleClient.VenuelessSlotForEdit = EditableSlot(id, hall: null) with { Location = "вул. Тестова, 1" };
        WizardSelfOn();
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/admin/schedule/new?from={id}");

        var cut = RenderPage(actorId: actor);

        cut.WaitForAssertion(() => Assert.Equal(1, _scheduleClient.VenuelessReads));
        Assert.Empty(cut.FindAll(".wiz"));
    }

    private void WizardSelfOn() => Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate(
        ));

    private static SlotEditDto EditableSlot(Guid id, Guid? hall, string eventType = "Class", ClassFormat format = ClassFormat.InPerson, DateTimeOffset? start = null, int? following = null, string status = "BookingOpen")
    {
        var at = start ?? DateTimeOffset.UtcNow.AddDays(3);
        return new SlotEditDto(
            id, "Ранкова хатха", at, at.AddHours(1), 12, hall, "Ashtanga Mysore", 15000, status, "Опис заняття", "/media/cover.jpg",
            FakeStudioInstructorClient.DefaultInstructorId, eventType, Format: format, InSeries: following is not null, FollowingCount: following ?? 0);
    }

    // #7317 E1 — an EDIT in the wizard is only for a class it can hold whole: an off-site class and anything not loaded keep the flat form.
    [Fact]
    public void EventWizardFlag_On_AnEditThatTheWizardCannotHold_KeepsTheFlatForm()
    {
        var id = Guid.NewGuid();
        // a class with neither a hall nor an online format (off-site)
        _scheduleClient.SlotForEdit = EditableSlot(id, null);

        var cut = RenderEditPage(id);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("form")));
        Assert.Empty(cut.FindAll(".wiz"));
    }

    [Fact]
    public void EventWizardFlag_On_AnEditOfASingleHallClass_OpensTheWizardOnItsOverview_WithSaveAndNoDraft()
    {
        var id = Guid.NewGuid();
        _scheduleClient.SlotForEdit = EditableSlot(id, FakeScheduleAdminClient.DefaultSpaceId);

        var cut = RenderEditPage(id);
        var dock = Services.GetRequiredService<ShellDockState>();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".wiz")));
        Assert.Empty(cut.FindAll("form"));
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "check");     // «Зберегти»
        Assert.DoesNotContain(dock.Current.Keys!, k => k.IconName == "draft"); // an existing class has no draft key
        Assert.Contains("Ранкова хатха", cut.Markup);                          // the overview is titled with the class
        Assert.StartsWith("Change class", cut.Find(".wiz-eyebrow").TextContent.Trim());   // board W1-M5-06 «Зміна заняття», not «New class»
        Assert.Contains(" · ", cut.Find(".wiz-eyebrow-aside").TextContent);            // board EditOverview: the class's day and start at the right of the eyebrow
    }

    [Fact]
    public async Task EventWizardFlag_On_EditSave_UpdatesTheSameSlot_AndCarriesTheCoverAndEverythingElseUnchanged()
    {
        var id = Guid.NewGuid();
        var start = DateTimeOffset.UtcNow.AddDays(3);
        _scheduleClient.SlotForEdit = EditableSlot(id, FakeScheduleAdminClient.DefaultSpaceId, start: start);

        var cut = RenderEditPage(id);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current?.Keys ?? [], k => k.IconName == "check"));

        await cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.IconName == "check").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.True(_scheduleClient.UpdateCalled));
        Assert.False(_scheduleClient.CreateCalled);
        Assert.Equal(id, _scheduleClient.LastUpdateSlotId);
        Assert.Equal("Ранкова хатха", _scheduleClient.LastUpdateTitle);
        Assert.Equal(12, _scheduleClient.LastUpdateCapacity);
        Assert.Equal(FakeScheduleAdminClient.DefaultSpaceId, _scheduleClient.LastUpdateHallId);
        Assert.Equal("Ashtanga Mysore", _scheduleClient.LastUpdateDiscipline);
        Assert.Equal(FakeStudioInstructorClient.DefaultInstructorId, _scheduleClient.LastUpdateInstructorId);
        Assert.Equal(15000, _scheduleClient.LastUpdatePriceKopecks);
        Assert.Equal("Опис заняття", _scheduleClient.LastUpdateDescription);
        Assert.Equal("/media/cover.jpg", _scheduleClient.LastUpdateCoverImageUrl);   // the wizard has no cover field: a save must not clear it
        Assert.Equal(start.ToUnixTimeSeconds() / 60, _scheduleClient.LastUpdateStartUtc.ToUnixTimeSeconds() / 60);
    }

    // ── #7317 E3: «Зберегти» of a class that belongs to a series asks which classes the edit is for ──

    private async Task<IRenderedComponent<CascadingValue<Task<AuthenticationState>>>> SaveSeriesClassAsync(int following)
    {
        var id = Guid.NewGuid();
        _scheduleClient.SlotForEdit = EditableSlot(id, FakeScheduleAdminClient.DefaultSpaceId, eventType: "Series", following: following);

        var cut = RenderEditPage(id);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current?.Keys ?? [], k => k.IconName == "check"));
        await cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.IconName == "check").OnClick.InvokeAsync());
        return cut;
    }

    [Fact]
    public async Task EventWizardFlag_On_SavingASeriesClassWithLaterOnes_AsksFirst_AndSavesNothingYet()
    {
        var cut = await SaveSeriesClassAsync(following: 3);

        cut.WaitForAssertion(() => Assert.Contains("Change this and the following classes?", cut.Markup));
        Assert.Contains("This and the following (3)", cut.Markup);
        Assert.Contains("Only this one", cut.Markup);
        Assert.False(_scheduleClient.UpdateCalled);
        Assert.False(_scheduleClient.SeriesCalled);
    }

    [Fact]
    public async Task EventWizardFlag_On_OnlyThis_SavesTheOneClass_AndSendsNoEventType()
    {
        var cut = await SaveSeriesClassAsync(following: 3);
        cut.WaitForAssertion(() => Assert.Contains("Only this one", cut.Markup));

        await cut.InvokeAsync(() => cut.FindAll("button").Single(b => b.TextContent.Trim() == "Only this one").Click());

        cut.WaitForAssertion(() => Assert.True(_scheduleClient.UpdateCalled));
        Assert.False(_scheduleClient.SeriesCalled);
        Assert.Null(_scheduleClient.LastUpdateEventType);   // a series cannot be retyped: nothing is sent, not «Class»
    }

    [Fact]
    public async Task EventWizardFlag_On_ThisAndFollowing_SavesTheSeries_NotTheSingleClass()
    {
        var cut = await SaveSeriesClassAsync(following: 3);
        cut.WaitForAssertion(() => Assert.Contains("This and the following (3)", cut.Markup));

        await cut.InvokeAsync(() => cut.FindAll("button").Single(b => b.TextContent.Trim() == "This and the following (3)").Click());

        cut.WaitForAssertion(() => Assert.True(_scheduleClient.SeriesCalled));
        Assert.False(_scheduleClient.UpdateCalled);
        Assert.Equal("Ранкова хатха", _scheduleClient.LastSeriesTitle);
    }

    [Fact]
    public async Task EventWizardFlag_On_ThisAndFollowing_WhenSomeClassesConflict_SaysHowManyAndWhy_AndStaysOnThePage()
    {
        _scheduleClient.SeriesResult = new SeriesEditResult(
            new ScheduleSlotDto(Guid.NewGuid(), "Ранкова хатха", DateTimeOffset.UtcNow.AddDays(3), DateTimeOffset.UtcNow.AddDays(3).AddHours(1), 12, "BookingOpen"),
            [new ScheduleSlotDto(Guid.NewGuid(), "Ранкова хатха", DateTimeOffset.UtcNow.AddDays(10), DateTimeOffset.UtcNow.AddDays(10).AddHours(1), 12, "BookingOpen")],
            [new SeriesEditConflict(new ScheduleSlotId(Guid.NewGuid()), DateTimeOffset.UtcNow.AddDays(17), "schedule.hall_unavailable"),
             new SeriesEditConflict(new ScheduleSlotId(Guid.NewGuid()), DateTimeOffset.UtcNow.AddDays(24), "schedule.hall_unavailable")]);
        var cut = await SaveSeriesClassAsync(following: 3);
        cut.WaitForAssertion(() => Assert.Contains("This and the following (3)", cut.Markup));

        await cut.InvokeAsync(() => cut.FindAll("button").Single(b => b.TextContent.Trim() == "This and the following (3)").Click());

        cut.WaitForAssertion(() => Assert.Contains("Not all classes were changed: 2 of 3 conflict", cut.Markup));
        Assert.Contains("The rest were changed", cut.Markup);
        Assert.DoesNotContain(((BunitNavigationManager)Services.GetRequiredService<NavigationManager>()).History, h => h.Uri == "/admin/schedule");
    }

    [Fact]
    public async Task EventWizardFlag_On_SavingTheLastClassOfASeries_AsksNothing_AndSavesIt()
    {
        var cut = await SaveSeriesClassAsync(following: 0);

        cut.WaitForAssertion(() => Assert.True(_scheduleClient.UpdateCalled));
        Assert.DoesNotContain("Change this and the following classes?", cut.Markup);
        Assert.False(_scheduleClient.SeriesCalled);
    }

    // QA #8119: a class stored with price 0 must go back as 0 — sending null makes the update write null and raise ScheduleUpdated for nothing (#4598).
    [Fact]
    public async Task EventWizardFlag_On_EditSave_OfAFreeClassStoredAsZero_SendsZeroBack()
    {
        var id = Guid.NewGuid();
        var at = DateTimeOffset.UtcNow.AddDays(3);
        _scheduleClient.SlotForEdit = new SlotEditDto(
            id, "Безкоштовна практика", at, at.AddHours(1), 12, FakeScheduleAdminClient.DefaultSpaceId, "Ashtanga Mysore", 0, "BookingOpen", null, null,
            FakeStudioInstructorClient.DefaultInstructorId);

        var cut = RenderEditPage(id);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current?.Keys ?? [], k => k.IconName == "check"));

        await cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.IconName == "check").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.True(_scheduleClient.UpdateCalled));
        Assert.Equal(0L, _scheduleClient.LastUpdatePriceKopecks);
    }

    // The page reads the studio's trial policy from Payments and hands it to the wizard: on the edit overview of a PRICED class the seats-and-price row carries
    // «first class free» only while the policy is on. Both halves are asserted in one test so the absence is not just a selector that never matched.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void EventWizardFlag_On_TheOverview_ShowsTheTrialSuffix_OnlyWhileTheStudiosPolicyIsOn(bool policyOn)
    {
        Services.AddSingleton<IPaymentProviderConnectionsClient>(new FakeTrialPolicyPaymentsClient(trialEnabled: policyOn));
        var id = Guid.NewGuid();
        _scheduleClient.SlotForEdit = EditableSlot(id, FakeScheduleAdminClient.DefaultSpaceId);   // priced: 150 UAH

        var cut = RenderEditPage(id);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".wzr-row")));
        cut.WaitForAssertion(() => Assert.Equal(policyOn, cut.Markup.Contains("first class free")));
    }

    // A class that has already begun can still be corrected (a description, a title): its UNMOVED start is not «in the past».
    [Fact]
    public async Task EventWizardFlag_On_EditSave_OfAClassThatHasBegun_StillSaves()
    {
        var id = Guid.NewGuid();
        var begun = DateTimeOffset.UtcNow.AddMinutes(-20);
        _scheduleClient.SlotForEdit = EditableSlot(id, FakeScheduleAdminClient.DefaultSpaceId, start: begun);

        var cut = RenderEditPage(id);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current?.Keys ?? [], k => k.IconName == "check"));

        await cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.IconName == "check").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.True(_scheduleClient.UpdateCalled));
    }

    // An online class has no hall and its link is not held by the wizard: saving needs neither, and sends no hall.
    [Fact]
    public async Task EventWizardFlag_On_EditSave_OfAnOnlineClass_NeedsNoLinkAndSendsNoHall()
    {
        var id = Guid.NewGuid();
        _scheduleClient.SlotForEdit = EditableSlot(id, hall: null, format: ClassFormat.Online);

        var cut = RenderEditPage(id);
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.Contains(dock.Current?.Keys ?? [], k => k.IconName == "check"));

        await cut.InvokeAsync(() => dock.Current!.Keys!.Single(k => k.IconName == "check").OnClick.InvokeAsync());

        cut.WaitForAssertion(() => Assert.True(_scheduleClient.UpdateCalled));
        Assert.Null(_scheduleClient.LastUpdateHallId);
    }

    // #7317 S5 — «Чернетка» in the wizard saves through the LENIENT draft client (CreateSlotDraftAsync), never the
    // flat form's CreateSlotAsync, and carries the one field a draft needs — the title (the host guards it). The
    // mapping (format default InPerson, no hall when online) is the page's; here a plain offline draft goes through.
    [Fact]
    public async Task EventWizardFlag_On_Draft_SavesThroughTheDraftClient_WithTheTitle()
    {
        var cut = RenderPage();
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));

        await cut.InvokeAsync(() => cut.FindAll("input.lf-input")[0].Change("Вечірня практика"));
        var draft = dock.Current!.Keys!.Single(k => k.IconName == "draft");
        await cut.InvokeAsync(() => draft.OnClick.InvokeAsync());

        // WaitForAssertion polls the render, not the clock — no Task.Delay flake (owner, 2026-10-19).
        cut.WaitForAssertion(() => Assert.True(_scheduleClient.DraftCalled));
        Assert.False(_scheduleClient.CreateCalled);   // the wizard draft never falls back to the flat-form create
        Assert.Equal("Вечірня практика", _scheduleClient.LastDraftTitle);
        Assert.Equal(ClassFormat.InPerson, _scheduleClient.LastDraftFormat);   // a plain offline class
    }

    // ── #7431: the wizard's «особисто» path saves WITHOUT a studio (Release.Scheduling.EventWizardSelf) ──

    private static EventWizardModel SelfModel(bool online = false, bool series = false)
    {
        var model = new EventWizardModel
        {
            Title = "Особисте заняття",
            Discipline = "Hatha",
            Seats = 6,
            Date = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(10)),
            Start = new TimeOnly(18, 0),
            Format = online ? EventFormat.Online : EventFormat.Offline,
            MeetingLink = online ? "https://meet.example.com/room" : string.Empty,
        };
        model.SetOrganiser(EventOrganiser.Self);
        model.SetPlace(EventPlace.Elsewhere);                // an address of her own; a rented hall has its own tests below
        model.Address = online ? string.Empty : "  вул. Тестова, 1  ";
        // D52-G1 — a series is three picked days a week apart (the first of them is `today`, so the test reads no clock of its own).
        if (series)
            model.SetPickedDays([model.Date, model.Date.AddDays(7), model.Date.AddDays(14)], model.Date);
        return model;
    }

    private (IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Cut, EventWizardHost Host, Guid Actor) RenderWizardAs()
    {
        var actor = Guid.NewGuid();
        var cut = RenderPage(actorId: actor);
        return (cut, cut.FindComponent<EventWizardHost>().Instance, actor);
    }

    // Review of #8216: a personal class belongs to the PERSON, and the booking flow pays the slot's owner — so «Передоплата» asks about her rail, never the studio's.
    [Fact]
    public void EventWizardSelf_Prepayment_IsLocked_WhenOnlyTheStudioHasARail()
    {
        Services.AddSingleton<IPaymentProviderConnectionsClient>(
            new PerSubjectPaymentsClient(connectedSubject: PaymentsSubject.Studio(_tenantId), provider: PaymentProvider.Monobank));

        var (cut, host, _) = RenderWizardAs();

        cut.WaitForAssertion(() => Assert.False(host.PrepayAvailable));
    }

    [Fact]
    public void EventWizardSelf_Prepayment_IsAvailable_WhenThePersonHasHerOwnRail()
    {
        var actor = Guid.NewGuid();
        Services.AddSingleton<IPaymentProviderConnectionsClient>(
            new PerSubjectPaymentsClient(connectedSubject: PaymentsSubject.Practitioner(actor), provider: PaymentProvider.Monobank));

        var cut = RenderPage(actorId: actor);
        var host = cut.FindComponent<EventWizardHost>().Instance;

        cut.WaitForAssertion(() => Assert.True(host.PrepayAvailable));
    }

    [Fact]
    public async Task EventWizardSelf_Draft_IsSavedWithNoTenant_ForTheTeacher()
    {
        var (cut, host, actor) = RenderWizardAs();

        await cut.InvokeAsync(() => host.OnSaveDraft.InvokeAsync(SelfModel()));

        Assert.True(_scheduleClient.DraftCalled);
        Assert.Null(_scheduleClient.LastDraftTenant);
        Assert.Equal(new PlatformActorId(actor), _scheduleClient.LastDraftActor);
        Assert.Null(_scheduleClient.LastDraftHallId);
        Assert.False(_scheduleClient.CreateCalled);
    }

    // #8531 — a draft of a repeating class used to save ONE class and drop the repeat without a word. It goes through the series-draft client now, with the pattern the publish path reads.
    [Fact]
    public async Task EventWizardSelf_DraftOfASeries_KeepsTheRepeat_NotASingleDraft()
    {
        var (cut, host, actor) = RenderWizardAs();

        await cut.InvokeAsync(() => host.OnSaveDraft.InvokeAsync(SelfModel(series: true)));

        Assert.True(_scheduleClient.SeriesDraftCalled);
        Assert.False(_scheduleClient.DraftCalled);
        Assert.False(_scheduleClient.CreateCalled);
        Assert.Null(_scheduleClient.LastSeriesDraftTenant);
        Assert.Equal(new PlatformActorId(actor), _scheduleClient.LastSeriesDraftActor);
        Assert.Equal(3, _scheduleClient.LastSeriesDraftCount);
    }

    [Fact]
    public async Task EventWizardSelf_DraftOfASingleClass_StaysASingleDraft()
    {
        var (cut, host, _) = RenderWizardAs();

        await cut.InvokeAsync(() => host.OnSaveDraft.InvokeAsync(SelfModel()));

        Assert.True(_scheduleClient.DraftCalled);
        Assert.False(_scheduleClient.SeriesDraftCalled);
    }

    // INV-SCH-020 (#8950, layer 4) — a draft of the teacher's own off-site class used to save WITHOUT the address she typed under «Інше місце» (the draft command has
    // no field for it), so opening it for booking later was refused with schedule.place_required. The address is now given to the draft right after it exists.
    [Fact]
    public async Task EventWizardSelf_DraftAtAnotherPlace_KeepsTheAddress()
    {
        var (cut, host, actor) = RenderWizardAs();
        var model = SelfModel();
        model.SetPlace(EventPlace.Elsewhere);
        model.Address = "  Park Shevchenko, by the fountain ";

        await cut.InvokeAsync(() => host.OnSaveDraft.InvokeAsync(model));

        var call = Assert.Single(_placeClient.Calls);
        Assert.Equal("Park Shevchenko, by the fountain", call.Location);
        Assert.Equal(new PlatformActorId(actor), call.Actor);
        Assert.Null(call.Geo);
    }

    [Fact]
    public async Task EventWizardSelf_DraftOfASeriesAtAnotherPlace_GivesEveryOccurrenceTheAddress()
    {
        var (cut, host, _) = RenderWizardAs();
        var model = SelfModel(series: true);
        model.SetPlace(EventPlace.Elsewhere);
        model.Address = "Park Shevchenko";

        await cut.InvokeAsync(() => host.OnSaveDraft.InvokeAsync(model));

        Assert.True(_scheduleClient.SeriesDraftCalled);
        Assert.Single(_placeClient.Calls);
        Assert.Equal("Park Shevchenko", _placeClient.Calls[0].Location);
    }

    [Fact]
    public async Task EventWizardSelf_DraftWithNoAddressYet_IsStillSaved_AndSetsNoPlace()
    {
        var (cut, host, _) = RenderWizardAs();
        var model = SelfModel();
        model.SetPlace(EventPlace.Elsewhere);
        model.Address = "   ";

        await cut.InvokeAsync(() => host.OnSaveDraft.InvokeAsync(model));

        Assert.True(_scheduleClient.DraftCalled);
        Assert.Empty(_placeClient.Calls);
    }

    [Fact]
    public async Task EventWizardSelf_DraftInARentedHall_SetsNoAddress()
    {
        var (cut, host, _) = RenderWizardAs();
        var model = SelfModel();
        model.SetPlace(EventPlace.InStudio);
        model.SetRental(Guid.NewGuid(), Guid.NewGuid());

        await cut.InvokeAsync(() => host.OnSaveDraft.InvokeAsync(model));

        Assert.Empty(_placeClient.Calls);
    }

    // #8529 — the draft used to be saved with discipline: null, so a class whose discipline was chosen in the wizard was opened later
    // from its sheet and refused with schedule.discipline_required. A draft keeps what was chosen; an empty field stays null (a draft may lack it).
    [Theory]
    [InlineData("Hatha", "Hatha")]
    [InlineData("  Hatha ", "Hatha")]
    [InlineData("", null)]
    public async Task EventWizard_Draft_KeepsTheChosenDiscipline(string chosen, string? saved)
    {
        var (cut, host, _) = RenderWizardAs();
        var model = SelfModel();
        model.Discipline = chosen;

        await cut.InvokeAsync(() => host.OnSaveDraft.InvokeAsync(model));

        Assert.True(_scheduleClient.DraftCalled);
        Assert.Equal(saved, _scheduleClient.LastDraftDiscipline);
    }

    [Fact]
    public async Task EventWizardSelf_Publish_GoesThroughTheVenuelessCreate_WithTheAddress_AndNotTheStudios()
    {
        var (cut, host, actor) = RenderWizardAs();

        await cut.InvokeAsync(() => host.OnPublish.InvokeAsync(SelfModel()));

        Assert.True(_scheduleClient.VenuelessCalled);
        Assert.False(_scheduleClient.CreateCalled);                      // the studio's create is never reached
        Assert.Equal(new PlatformActorId(actor), _scheduleClient.LastVenuelessActor);
        Assert.Equal("вул. Тестова, 1", _scheduleClient.LastVenuelessLocation);
        Assert.Equal(ClassFormat.InPerson, _scheduleClient.LastVenuelessFormat);
        Assert.Equal("/calendar", new Uri(Services.GetRequiredService<NavigationManager>().Uri).AbsolutePath);
    }

    [Fact]
    public async Task EventWizardSelf_PublishOfAnOnlineClass_CarriesNoAddress()
    {
        var (cut, host, _) = RenderWizardAs();

        await cut.InvokeAsync(() => host.OnPublish.InvokeAsync(SelfModel(online: true)));

        Assert.True(_scheduleClient.VenuelessCalled);
        Assert.Null(_scheduleClient.LastVenuelessLocation);
        Assert.Equal(ClassFormat.Online, _scheduleClient.LastVenuelessFormat);
    }

    [Fact]
    public async Task EventWizardSelf_PublishOfASeries_GoesThroughTheVenuelessSeries_WithTheAddress()
    {
        var (cut, host, actor) = RenderWizardAs();

        await cut.InvokeAsync(() => host.OnPublish.InvokeAsync(SelfModel(series: true)));

        Assert.True(_scheduleClient.VenuelessSeriesCalled);
        Assert.False(_scheduleClient.SeriesCalled);
        Assert.False(_scheduleClient.VenuelessCalled);
        Assert.Equal(new PlatformActorId(actor), _scheduleClient.LastVenuelessActor);
        Assert.Equal("вул. Тестова, 1", _scheduleClient.LastVenuelessSeriesLocation);
        Assert.Equal(3, _scheduleClient.LastVenuelessSeriesCount);
    }

    // A personal class in a RENTED hall: her draft with no studio, placed in the studio's hall, then opened under the studio — in that order, for that slot and hall.
    [Fact]
    public async Task EventWizardSelf_PublishInARentedHall_DraftsPlacesAndOpens_InThatOrder()
    {
        var (cut, host, actor) = RenderWizardAs();
        var studio = Guid.NewGuid();
        var hall = Guid.NewGuid();
        var model = SelfModel();
        model.SetPlace(EventPlace.InStudio);
        model.SetRental(studio, hall);

        await cut.InvokeAsync(() => host.OnPublish.InvokeAsync(model));

        Assert.Equal(["draft", "place", "open-own"], _scheduleClient.RentedSequence);
        Assert.Null(_scheduleClient.LastDraftTenant);                               // the draft is hers, with no studio, until it is placed
        Assert.Equal(new PlatformActorId(actor), _scheduleClient.LastDraftActor);
        Assert.Equal(_scheduleClient.LastDraftId, _scheduleClient.Placed!.Value.Slot);
        Assert.Equal(new TenantId(studio), _scheduleClient.Placed!.Value.Studio);
        Assert.Equal(hall, _scheduleClient.Placed!.Value.Hall);
        Assert.Equal((new PlatformActorId(actor), _scheduleClient.LastDraftId!.Value), _scheduleClient.OpenedOwn);   // opened through HER door: the owner is checked
        Assert.Null(_scheduleClient.Opened);                                                                          // never through the studio's, authorised by a tenant id alone
        Assert.False(_scheduleClient.VenuelessCalled);
        Assert.False(_scheduleClient.CreateCalled);
        Assert.Equal("/calendar", new Uri(Services.GetRequiredService<NavigationManager>().Uri).AbsolutePath);
    }

    // The draft of a personal class in a rented hall places nothing: a draft stays the person's alone, and it remembers the hall to take when it is opened (#11695).
    [Fact]
    public async Task EventWizardSelf_DraftInARentedHall_IsOnlyADraft_ThatRemembersTheHall()
    {
        var (cut, host, _) = RenderWizardAs();
        var studio = Guid.NewGuid();
        var hall = Guid.NewGuid();
        var model = SelfModel();
        model.SetPlace(EventPlace.InStudio);
        model.SetRental(studio, hall);

        await cut.InvokeAsync(() => host.OnSaveDraft.InvokeAsync(model));

        Assert.Equal(["draft"], _scheduleClient.RentedSequence);
        Assert.Null(_scheduleClient.LastDraftTenant);
        Assert.Equal(new PlannedLeasedHall(new TenantId(studio), new HallId(hall)), _scheduleClient.LastDraftRentedHall);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task EventWizardSelf_ADraftHeldElsewhereOrOnline_RemembersNoHall(bool online)
    {
        var (cut, host, _) = RenderWizardAs();
        var model = SelfModel(online);

        await cut.InvokeAsync(() => host.OnSaveDraft.InvokeAsync(model));

        Assert.Equal(["draft"], _scheduleClient.RentedSequence);
        Assert.Null(_scheduleClient.LastDraftRentedHall);
    }

    // The step lists the teacher's ACTIVE rentals of a NAMED hall, read by the page once the personal path is on; a lease for «every hall» has no hall to choose and is left out.
    [Fact]
    public void EventWizardSelf_ThePageReadsTheActiveNamedRentals_ForTheStep()
    {
        var actor = Guid.NewGuid();
        var studio = Guid.NewGuid();
        var hall = Guid.NewGuid();
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate(
            ));
        Services.AddSingleton<FlowOS.Web.Leasing.IHostLeaseClient>(new FixedHostLeaseClient(studio, actor, hall, "Камерний зал", "Йога-лофт «Тиша»"));

        var cut = RenderPage(actorId: actor);

        cut.WaitForAssertion(() => Assert.Single(cut.FindComponent<EventWizardHost>().Instance.Rentals));
        var rental = cut.FindComponent<EventWizardHost>().Instance.Rentals[0];
        Assert.Equal((studio, hall, "Камерний зал", "Йога-лофт «Тиша»"), (rental.StudioTenantId, rental.HallId, rental.HallName, rental.StudioName));
    }

    [Fact]
    public void EventWizardSelf_ALeaseForEveryHall_IsNotListed_ForThereIsNoHallToChoose()
    {
        var actor = Guid.NewGuid();
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate(
            ));
        Services.AddSingleton<FlowOS.Web.Leasing.IHostLeaseClient>(new FixedHostLeaseClient(Guid.NewGuid(), actor, hallId: null, studioName: "Студія"));

        var cut = RenderPage(actorId: actor);

        Assert.Empty(cut.FindComponent<EventWizardHost>().Instance.Rentals);
    }

    // A publish that breaks halfway leaves no draft behind: the draft this attempt made is removed, the refusal is shown, and a retry starts clean (review of #8199).
    [Fact]
    public async Task EventWizardSelf_IfThePlacementRefuses_TheDraftIsRemoved_AndNothingIsOpened()
    {
        var (cut, host, _) = RenderWizardAs();
        _scheduleClient.PlaceFailureKey = "schedule.no_lease_for_hall";
        var model = SelfModel();
        model.SetPlace(EventPlace.InStudio);
        model.SetRental(Guid.NewGuid(), Guid.NewGuid());

        await cut.InvokeAsync(() => host.OnPublish.InvokeAsync(model));

        Assert.Equal(["draft", "place", "discard"], _scheduleClient.RentedSequence);
        Assert.Equal([_scheduleClient.LastDraftId!.Value], _scheduleClient.Discarded);
        Assert.Null(_scheduleClient.OpenedOwn);
        Assert.DoesNotContain("/calendar", Services.GetRequiredService<NavigationManager>().Uri);     // the person stays on the wizard with the message
    }

    [Fact]
    public async Task EventWizardSelf_IfTheOpeningRefuses_TheDraftIsRemoved_AndARetryMakesExactlyOneNew()
    {
        var (cut, host, _) = RenderWizardAs();
        _scheduleClient.OpenOwnFailureKey = "schedule.online_class_quota_exceeded";
        var model = SelfModel();
        model.SetPlace(EventPlace.InStudio);
        model.SetRental(Guid.NewGuid(), Guid.NewGuid());

        await cut.InvokeAsync(() => host.OnPublish.InvokeAsync(model));
        var first = _scheduleClient.LastDraftId!.Value;
        Assert.Equal([first], _scheduleClient.Discarded);

        _scheduleClient.OpenOwnFailureKey = null;
        await cut.InvokeAsync(() => host.OnPublish.InvokeAsync(model));

        Assert.Equal(["draft", "place", "open-own", "discard", "draft", "place", "open-own"], _scheduleClient.RentedSequence);
        Assert.NotEqual(first, _scheduleClient.LastDraftId);
        Assert.Equal((_scheduleClient.OpenedOwn!.Value.Slot), _scheduleClient.LastDraftId);   // the retry opened the NEW one; the first is gone
    }

    // The personal class carries the terms the teacher set on step 4 — a draft, a class, a series and the rented-hall draft all do; the studio's own class carries none (its own rules).
    [Fact]
    public async Task EventWizardSelf_TheTermsOfStep4_TravelWithEveryPersonalSave()
    {
        var (cut, host, _) = RenderWizardAs();
        var expected = new FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms(
            FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTiming.Prepay, FlowOS.Modules.Scheduling.Domain.ValueObjects.TrialOfferKind.Percent, 30);
        EventWizardModel Terms(bool series = false)
        {
            var m = SelfModel(series: series);
            m.Price = 350m;
            m.PayTiming = FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTiming.Prepay;
            m.Trial = EventTrial.Custom;
            m.CustomTrialPercent = 30;
            return m;
        }

        await cut.InvokeAsync(() => host.OnSaveDraft.InvokeAsync(Terms()));
        Assert.Equal(expected, _scheduleClient.LastDraftTerms);

        await cut.InvokeAsync(() => host.OnPublish.InvokeAsync(Terms()));
        Assert.Equal(expected, _scheduleClient.LastVenuelessTerms);

        await cut.InvokeAsync(() => host.OnPublish.InvokeAsync(Terms(series: true)));
        Assert.Equal(expected, _scheduleClient.LastVenuelessSeriesTerms);
    }

    // #7431 S6b (D21-O3): «Чернетка» of a request is the teacher's own draft naming the studio; «Надіслати студії» files it. The hall is the studio's to assign, so none is carried.
    private static EventWizardModel RequestModel(Guid studio)
    {
        var model = SelfModel();
        model.SetRequestedStudio(studio, "Йога-лофт «Тиша»");
        model.Price = 350m;
        return model;
    }

    [Fact]
    public async Task EventWizardRequest_Draft_IsTheTeachersOwnDraftNamingTheStudio_AndSendsNothing()
    {
        var (cut, host, actor) = RenderWizardAs();
        var requests = Services.GetRequiredService<FlowOS.Web.Scheduling.IHostingRequestClient>();
        var studio = Guid.NewGuid();

        await cut.InvokeAsync(() => host.OnSaveDraft.InvokeAsync(RequestModel(studio)));

        await requests.Received(1).SaveRequestDraftAsync(
            new PlatformActorId(actor), studio, Arg.Is<FlowOS.Web.Scheduling.HostingRequestDraft>(d => d.Title == "Особисте заняття" && d.Seats == 6 && d.PriceKopecks == 35000),
            Arg.Any<CancellationToken>());
        await requests.DidNotReceiveWithAnyArgs().SendRequestAsync(default, default, default!, default);
    }

    // #8266 c — the teacher reopens her draft from «Календар» (?draft=<id>): the wizard opens in CREATE on «Перевірка», filled from the stored draft. «Надіслати студії» sends THAT draft,
    // «Чернетка» saves into it, and a save that is no longer the same request (another studio, another format) is a new object that replaces it.
    private static readonly Guid ReopenedStudio = Guid.NewGuid();

    private static FlowOS.Web.Scheduling.HostingRequestDraftDetail ReopenedDraft(Guid id, Guid? studio = null, DateTimeOffset? start = null, int? seats = 10, string? discipline = "Hatha")
    {
        var at = start ?? DateTimeOffset.UtcNow.AddDays(10);
        return new FlowOS.Web.Scheduling.HostingRequestDraftDetail(
            id, studio ?? ReopenedStudio, "Йога-лофт «Тиша»", "Вечірня віньяса", start is null && discipline is null ? null : at, start is null && discipline is null ? null : at.AddHours(1), seats,
            discipline, 35000, null, ClassFormat.InPerson, null, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms.Default);
    }

    private (IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Cut, EventWizardHost Host, Guid Actor, Guid DraftId, FlowOS.Web.Scheduling.IHostingRequestClient Requests) RenderReopened(
        FlowOS.Web.Scheduling.HostingRequestDraftDetail? stored = null, bool found = true)
    {
        var actor = Guid.NewGuid();
        var draftId = stored?.DraftId ?? Guid.NewGuid();
        var requests = Substitute.For<FlowOS.Web.Scheduling.IHostingRequestClient>();
        Services.AddSingleton(requests);
        requests.GetRequestDraftAsync(new PlatformActorId(actor), draftId, Arg.Any<CancellationToken>())
            .Returns(found ? stored ?? ReopenedDraft(draftId) : null);
        var cut = RenderPageWithActor(actor, url: $"/admin/schedule/new?draft={draftId}");
        return (cut, cut.FindComponent<EventWizardHost>().Instance, actor, draftId, requests);
    }

    [Fact]
    public void EventWizardReopenedDraft_OpensInCreate_OnTheReview_FilledFromTheDraft()
    {
        var (cut, host, _, _, _) = RenderReopened();

        var model = host.Resume!;
        Assert.True(model.IsRequest);
        Assert.Equal(ReopenedStudio, model.RequestedStudioId);
        Assert.Equal("Вечірня віньяса", model.Title);
        Assert.Equal(10, model.Seats);
        Assert.Equal(350m, model.Price);
        Assert.Equal(EventWizardModel.ReviewStep, host.ResumeStep);
        Assert.Contains("Йога-лофт «Тиша»", cut.Markup);
        Assert.Contains("Вечірня віньяса", cut.Markup);
    }

    [Fact]
    public void EventWizardReopenedDraft_WithoutATime_OpensOnTheWhenStep_NotOnADefaultNobodyChose()
    {
        var id = Guid.NewGuid();
        var (_, host, _, _, _) = RenderReopened(ReopenedDraft(id, start: null, seats: null, discipline: "Hatha") with { StartUtc = null, EndUtc = null });

        Assert.Equal(2, host.ResumeStep);
    }

    [Fact]
    public async Task EventWizardReopenedDraft_Finish_SendsTheSameDraft_NotANewOne()
    {
        var (cut, host, actor, draftId, requests) = RenderReopened();

        await cut.InvokeAsync(() => host.OnPublish.InvokeAsync(host.Resume!));

        await requests.Received(1).SendExistingRequestDraftAsync(
            new PlatformActorId(actor), draftId, Arg.Is<FlowOS.Web.Scheduling.HostingRequestDraft>(d => d.Title == "Вечірня віньяса" && d.Seats == 10), Arg.Any<CancellationToken>());
        await requests.DidNotReceiveWithAnyArgs().SendRequestAsync(default, default, default!, default);
        Assert.Empty(_scheduleClient.Discarded);
    }

    [Fact]
    public async Task EventWizardReopenedDraft_Draft_SavesIntoTheSameDraft_AndMakesNoSecond()
    {
        var (cut, host, actor, draftId, requests) = RenderReopened();
        host.Resume!.Title = "Нова назва";

        await cut.InvokeAsync(() => host.OnSaveDraft.InvokeAsync(host.Resume!));

        await requests.Received(1).ReviseRequestDraftAsync(
            new PlatformActorId(actor), draftId, Arg.Is<FlowOS.Web.Scheduling.HostingRequestDraft>(d => d.Title == "Нова назва"), Arg.Any<CancellationToken>());
        await requests.DidNotReceiveWithAnyArgs().SaveRequestDraftAsync(default, default, default!, default);
        Assert.Empty(_scheduleClient.Discarded);
    }

    [Fact]
    public async Task EventWizardReopenedDraft_AnotherStudio_IsANewDraft_AndTheOldOneIsRemoved()
    {
        var (cut, host, actor, draftId, requests) = RenderReopened();
        var other = Guid.NewGuid();
        host.Resume!.SetRequestedStudio(other, "Студія «Рух»");

        await cut.InvokeAsync(() => host.OnSaveDraft.InvokeAsync(host.Resume!));

        await requests.Received(1).SaveRequestDraftAsync(new PlatformActorId(actor), other, Arg.Any<FlowOS.Web.Scheduling.HostingRequestDraft>(), Arg.Any<CancellationToken>());
        await requests.DidNotReceiveWithAnyArgs().ReviseRequestDraftAsync(default, default, default!, default);
        Assert.Equal([draftId], _scheduleClient.Discarded);
    }

    [Fact]
    public async Task EventWizardReopenedDraft_ASaveThatFails_DoesNotRemoveTheDraft()
    {
        var (cut, host, _, _, requests) = RenderReopened();
        var other = Guid.NewGuid();
        host.Resume!.SetRequestedStudio(other, "Студія «Рух»");
        requests.SaveRequestDraftAsync(default, default, default!, default).ReturnsForAnyArgs<Task<Guid>>(_ => throw new InvalidOperationException("schedule.slot_title_required"));

        await cut.InvokeAsync(() => host.OnSaveDraft.InvokeAsync(host.Resume!));

        Assert.Empty(_scheduleClient.Discarded);
    }

    [Fact]
    public void EventWizardReopenedDraft_NotFound_ShowsTheMessage_AndOpensTheBlankWizard()
    {
        var (cut, host, _, _, _) = RenderReopened(found: false);

        Assert.Null(host.Resume);
        Assert.Contains("This request draft was not found.", cut.Markup);
    }

    [Fact]
    public async Task EventWizardRequest_Finish_SendsTheRequestToTheStudio_NotACreate()
    {
        var (cut, host, actor) = RenderWizardAs();
        var requests = Services.GetRequiredService<FlowOS.Web.Scheduling.IHostingRequestClient>();
        var studio = Guid.NewGuid();

        await cut.InvokeAsync(() => host.OnPublish.InvokeAsync(RequestModel(studio)));

        await requests.Received(1).SendRequestAsync(
            new PlatformActorId(actor), studio, Arg.Is<FlowOS.Web.Scheduling.HostingRequestDraft>(d => d.Discipline == "Hatha" && d.Terms != null), Arg.Any<CancellationToken>());
        Assert.Null(_scheduleClient.LastVenuelessTerms);       // no class was created for it
    }

    [Fact]
    public async Task EventWizard_TheStudiosOwnClass_CarriesNoTerms()
    {
        var (cut, host, _) = RenderWizardAs();
        var model = SelfModel();
        model.SetOrganiser(EventOrganiser.OwnSpace);
        model.SetPlace(EventPlace.InStudio);
        model.SetHall(FakeScheduleAdminClient.DefaultSpaceId, 12);
        model.InstructorId = FakeStudioInstructorClient.DefaultInstructorId;
        model.Trial = EventTrial.Free;                       // ignored: the studio's own policy governs

        await cut.InvokeAsync(() => host.OnSaveDraft.InvokeAsync(model));

        Assert.Null(_scheduleClient.LastDraftTerms);
    }

    // #8849 / D52-C8 — a studio class published from the calendar returns to the calendar on its own date, naming the class; from anywhere else it keeps the schedule.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task EventWizard_StudioPublish_ReturnsToTheCalendarOnlyWhenTheEntryCameFromThere(bool fromCalendar)
    {
        var (cut, host, _) = RenderWizardAs();
        Services.GetRequiredService<NavigationManager>().NavigateTo(
            fromCalendar ? "/admin/schedule/new?date=2026-10-31&returnUrl=%2Fcalendar" : "/admin/schedule/new?date=2026-10-31");
        var model = SelfModel();
        model.SetOrganiser(EventOrganiser.OwnSpace);
        model.SetPlace(EventPlace.InStudio);
        model.SetHall(FakeScheduleAdminClient.DefaultSpaceId, 12);
        model.InstructorId = FakeStudioInstructorClient.DefaultInstructorId;
        model.Date = new DateOnly(2026, 10, 31);

        await cut.InvokeAsync(() => host.OnPublish.InvokeAsync(model));

        Assert.True(_scheduleClient.CreateCalled);
        var landed = new Uri(Services.GetRequiredService<NavigationManager>().Uri);
        if (fromCalendar)
        {
            Assert.Equal("/calendar", landed.AbsolutePath);
            Assert.Contains("date=2026-10-31", landed.Query);
            Assert.Contains("created=", landed.Query);
        }
        else
        {
            Assert.EndsWith("/admin/schedule", landed.AbsolutePath);
        }
    }

    // A session with no platform actor cannot own a personal class: the person is told, not left on a page that did nothing (review of #8193).
    [Fact]
    public async Task EventWizardSelf_WithNoActor_ShowsAMessage_AndCreatesNothing()
    {
        var cut = RenderPage();
        var host = cut.FindComponent<EventWizardHost>().Instance;

        await cut.InvokeAsync(() => host.OnPublish.InvokeAsync(SelfModel()));

        Assert.False(_scheduleClient.VenuelessCalled);
        Assert.False(_scheduleClient.CreateCalled);
        Assert.Contains("unexpected error", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    // ── #11693: a teacher with NO studio — no tenant claim at all — runs their own class in the same wizard ──

    private (IRenderedComponent<CascadingValue<Task<AuthenticationState>>> Cut, EventWizardHost Host, Guid Actor) RenderWizardWithNoStudio(
        string url = "/admin/schedule/new", Guid? actorId = null, bool selfPath = true)
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate(selfPath
            ? []
            : []));
        Services.GetRequiredService<NavigationManager>().NavigateTo(url);
        ViewAs(AppFacet.Teacher);
        var actor = actorId ?? Guid.NewGuid();
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Teacher with no studio"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Teacher),
            new Claim("platform_actor_id", actor.ToString()),
        ], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<CreateSlotPage>());
        var hosts = cut.FindComponents<EventWizardHost>();
        return (cut, hosts.Count == 0 ? null! : hosts[0].Instance, actor);
    }

    [Fact]
    public void ATeacherWithNoStudio_CanPickADiscipline()
    {
        var (cut, host, _) = RenderWizardWithNoStudio();

        cut.WaitForAssertion(() => Assert.Contains(host.Disciplines, d => d.Value == "Ashtanga Mysore"));
    }

    // No organiser row is drawn (there is no choice), so the wizard itself must start as the person's own class.
    [Fact]
    public void ATeacherWithNoStudio_StartsAsTheOrganiser()
    {
        var (cut, _, _) = RenderWizardWithNoStudio();

        Assert.True(cut.FindComponent<EventWizardPreview>().Instance.Model.IsSelf);
    }

    [Fact]
    public void ATeacherWithNoStudio_SeesTheRentalTheWizardWasOpenedFor()
    {
        var actor = Guid.NewGuid();
        var studio = Guid.NewGuid();
        var hall = Guid.NewGuid();
        Services.AddSingleton<FlowOS.Web.Leasing.IHostLeaseClient>(new FixedHostLeaseClient(studio, actor, hall, "Камерний зал", "Йога-лофт «Тиша»"));

        var (cut, host, _) = RenderWizardWithNoStudio(
            $"/admin/schedule/new?rentalStudio={studio}&rentalHall={hall}&at=2099-05-04T10:00:00Z&minutes=90", actor);

        cut.WaitForAssertion(() => Assert.Single(host.Rentals));
        var model = cut.FindComponent<EventWizardPreview>().Instance.Model;
        Assert.Equal((true, studio, hall), (model.IsSelf, model.RentalStudioId, model.RentalHallId));
    }

    [Fact]
    public async Task ATeacherWithNoStudio_SavesADraft_AndLandsOnTheCalendar()
    {
        var (cut, host, actor) = RenderWizardWithNoStudio();

        await cut.InvokeAsync(() => host.OnSaveDraft.InvokeAsync(SelfModel()));

        Assert.Equal(["draft"], _scheduleClient.RentedSequence);
        Assert.Null(_scheduleClient.LastDraftTenant);
        Assert.Equal(new PlatformActorId(actor), _scheduleClient.LastDraftActor);
        Assert.Equal("/calendar", new Uri(Services.GetRequiredService<NavigationManager>().Uri).AbsolutePath);
    }

    [Fact]
    public async Task ATeacherWithNoStudio_PublishesAClassInARentedHall()
    {
        var (cut, host, actor) = RenderWizardWithNoStudio();
        var model = SelfModel();
        model.SetPlace(EventPlace.InStudio);
        model.SetRental(Guid.NewGuid(), Guid.NewGuid());

        await cut.InvokeAsync(() => host.OnPublish.InvokeAsync(model));

        Assert.Equal(["draft", "place", "open-own"], _scheduleClient.RentedSequence);
        Assert.Equal((new PlatformActorId(actor), _scheduleClient.LastDraftId!.Value), _scheduleClient.OpenedOwn);
        Assert.False(_scheduleClient.CreateCalled);
    }

    [Fact]
    public async Task ATeacherWithNoStudio_PublishesAClassAtAnAddressOfTheirOwn()
    {
        var (cut, host, _) = RenderWizardWithNoStudio();

        await cut.InvokeAsync(() => host.OnPublish.InvokeAsync(SelfModel()));

        Assert.True(_scheduleClient.VenuelessCalled);
        Assert.False(_scheduleClient.CreateCalled);
    }

    [Fact]
    public void ATeacherWithNoStudio_IsOfferedPrepayment_WhenTheirOwnRailCanCharge()
    {
        var actor = Guid.NewGuid();
        Services.AddSingleton<IPaymentProviderConnectionsClient>(
            new PerSubjectPaymentsClient(connectedSubject: PaymentsSubject.Practitioner(actor), provider: PaymentProvider.Monobank));

        var (cut, host, _) = RenderWizardWithNoStudio(actorId: actor);

        cut.WaitForAssertion(() => Assert.True(host.PrepayAvailable));
    }

    [Fact]
    public void ATeacherWithNoStudio_CancelsToTheCalendar_NotToAStudioSchedule()
    {
        var (_, host, _) = RenderWizardWithNoStudio();

        Assert.Equal("/calendar", host.CancelHref);
    }

    // The studio's own organiser is unchanged by any of the above: the same model with the default organiser still creates in the studio.
    [Fact]
    public async Task EventWizard_WithTheStudiosOwnOrganiser_StillCreatesInTheStudio()
    {
        var (cut, host, _) = RenderWizardAs();
        var model = SelfModel();
        model.SetOrganiser(EventOrganiser.OwnSpace);
        model.SetPlace(EventPlace.InStudio);
        model.SetHall(FakeScheduleAdminClient.DefaultSpaceId, 12);
        model.InstructorId = FakeStudioInstructorClient.DefaultInstructorId;

        await cut.InvokeAsync(() => host.OnPublish.InvokeAsync(model));

        Assert.True(_scheduleClient.CreateCalled);
        Assert.False(_scheduleClient.VenuelessCalled);
    }

    private readonly Guid _tenantId = Guid.NewGuid();

    // Pro by default (no limit); a test about the weekly online limit sets Answer or Failure.
    private sealed class FakeQuotaClient : FlowOS.Web.Scheduling.IOnlineWeekQuotaClient
    {
        public OnlineWeekQuota Answer { get; set; } = new(null, true, default);

        public Exception? Failure { get; set; }

        public List<(TenantId? Tenant, OnlineWeekSeries? Series)> Asked { get; } = [];

        public Task<OnlineWeekQuota> GetAsync(
            TenantId? tenantId, PlatformActorId? actorId, IReadOnlyCollection<DateTimeOffset> startsUtc, OnlineWeekSeries? series, CancellationToken cancellationToken)
        {
            Asked.Add((tenantId, series));
            return Failure is null ? Task.FromResult(Answer) : Task.FromException<OnlineWeekQuota>(Failure);
        }
    }

    // #6603 — rostering a studio's teachers is a host act. A studio's own Teacher reaches this form with the
    // tenant claim and no Host role, and used to be offered «add a teacher» on an empty roster.
    [Fact]
    public void AnEmptyRoster_DoesNotOfferToAddATeacher_ToAStudiosTeacher()
    {
        _instructorClient.NoInstructors = true;
        UseRealAuthorization();
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Studio teacher"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Teacher),
            new Claim("tenant_id", _tenantId.ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateSlotPage>());

        Assert.Contains(cut.FindAll(".op-label"), l => l.TextContent.Contains("Discipline")); // the form did render
        Assert.DoesNotContain("/practitioner/instructors/new", cut.Markup);
        Assert.DoesNotContain("Add a teacher", cut.Markup);
    }

    // #3261 — edit prefill: the select starts on the slot's current instructor, so an ordinary edit does
    // not silently reassign the class to whoever the host happens to pick again.
    [Fact]
    public void Edit_Prefills_TheSlotsCurrentInstructor()
    {
        var slotId = Guid.NewGuid();
        _scheduleClient.SlotForEdit = new SlotEditDto(
            slotId, "Existing", DateTimeOffset.UtcNow.AddDays(1), DateTimeOffset.UtcNow.AddDays(1).AddHours(1),
            12, null, "Ashtanga Mysore", null, "BookingOpen", null, null,
            FakeStudioInstructorClient.DefaultInstructorId);

        // #10828 7a — a class with no hall is the one an edit still opens on the flat form.
        var cut = RenderEditPage(slotId);

        // The single-entry roster renders as OptionPicker's Static mode — its value shows as the
        // resolved option's OWN label, not a raw id, so the assertion reads the same fact by name.
        var opField = cut.FindAll(".op-label").First(l => l.TextContent.Contains("Teacher")).ParentElement!;
        Assert.Equal("Олена Ковальчук", opField.QuerySelector(".op-static-value")!.TextContent);
    }

    // #3330 — the type is now a real property: it renders in edit mode too, prefilled from the stored
    // value, so a saved master-class reads back as «Майстер-клас» instead of the pre-#3330 lie («Заняття»
    // for every saved type, because the control did not exist in edit mode at all).
    [Fact]
    public void Should_Offer_The_Event_Type_In_Edit_Mode_Prefilled_From_Stored_Value()
    {
        var id = Guid.NewGuid();
        var start = new DateTimeOffset(2026, 3, 1, 9, 0, 0, TimeSpan.Zero);
        _scheduleClient.SlotForEdit = new SlotEditDto(id, "Morning Flow", start, start.AddHours(1), 12, null, null, null, "Draft",
            EventType: "Masterclass");

        var cut = RenderEditPage(id);

        cut.WaitForAssertion(() => Assert.Equal("masterclass", SelectedType(cut)));
    }

    // A single occurrence cannot be retyped into or out of a recurrence group after the fact — that would
    // mean generating or deleting sibling slots, which this form does not do — so a stored Series slot
    // shows the control but never offers it as a choice.
    [Fact]
    public void Should_Disable_The_Event_Type_In_Edit_Mode_When_Stored_As_Series()
    {
        var id = Guid.NewGuid();
        var start = new DateTimeOffset(2026, 3, 1, 9, 0, 0, TimeSpan.Zero);
        _scheduleClient.SlotForEdit = new SlotEditDto(id, "Morning Flow", start, start.AddHours(1), 12, null, null, null, "Draft",
            EventType: "Series");

        var cut = RenderEditPage(id);

        cut.WaitForAssertion(() => Assert.Equal("series", SelectedType(cut)));
        Assert.All(TypeOpField(cut).QuerySelectorAll(".opt-chip"), chip => Assert.True(chip.HasAttribute("disabled")));
    }

    // The companion to the above: Class/Masterclass stay a free relabelling in edit mode — only Series is
    // locked, because only Series requires sibling slots this form cannot create or remove.
    [Fact]
    public void Should_Not_Disable_The_Event_Type_In_Edit_Mode_When_Stored_As_Class()
    {
        var id = Guid.NewGuid();
        var start = new DateTimeOffset(2026, 3, 1, 9, 0, 0, TimeSpan.Zero);
        _scheduleClient.SlotForEdit = new SlotEditDto(id, "Morning Flow", start, start.AddHours(1), 12, null, null, null, "Draft");

        var cut = RenderEditPage(id);

        cut.WaitForAssertion(() => Assert.Contains(cut.FindAll(".op-label"), l => l.TextContent.Contains("Event type")));
        Assert.All(TypeOpField(cut).QuerySelectorAll(".opt-chip"), chip => Assert.False(chip.HasAttribute("disabled")));
    }

    // The exact round trip #3330 exists to make possible: retyping a saved class in edit mode and saving
    // carries the NEW type into UpdateSlotAsync, not the one that was loaded.
    [Fact]
    public void Should_Pass_The_Retyped_EventType_To_UpdateSlot()
    {
        var id = Guid.NewGuid();
        var start = new DateTimeOffset(2026, 3, 1, 9, 0, 0, TimeSpan.Zero);
        _scheduleClient.SlotForEdit = new SlotEditDto(id, "Morning Flow", start, start.AddHours(1), 12, null, null, null, "Draft");

        var cut = RenderEditPage(id);
        cut.WaitForAssertion(() => Assert.Equal("Morning Flow", TitleValue(cut)));

        SelectType(cut, "masterclass");
        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.True(_scheduleClient.UpdateCalled);
        Assert.Equal(ScheduleEventType.Masterclass, _scheduleClient.LastUpdateEventType);
    }

    // A Teacher may create a single one-off class (#2763/#2778), so for them there is exactly one option —
    // and a select offering one choice is not a choice. The coercion in OnParametersSetAsync stays the
    // enforcement; hiding the control is only the affordance.
    [Fact]
    public void Should_Not_Offer_The_Event_Type_To_A_Teacher()
    {
        UseRealAuthorization();
        var cut = RenderPageAs(FlowOSRoles.Teacher);

        Assert.DoesNotContain(cut.FindAll(".op-label"), l => l.TextContent.Contains("Event type"));
    }

    // #5844 open question 5, resolved: Оформлення defaults COLLAPSED on a fresh edit load with no cover
    // and no hall photo — there is nothing in it worth surfacing unasked.
    [Fact]
    public void AppearanceAccordion_DefaultsCollapsed_InEditMode_WhenNoCoverOrHallPhotoExists()
    {
        var id = Guid.NewGuid();
        var start = new DateTimeOffset(2026, 3, 1, 9, 0, 0, TimeSpan.Zero);
        _scheduleClient.SlotForEdit = new SlotEditDto(id, "Morning Flow", start, start.AddHours(1), 12, null, "Yin", null, "Draft");

        var cut = RenderEditPage(id);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.fac-head")));
        var header = cut.FindAll("button.fac-head").First(b => b.TextContent.Contains("Appearance"));
        Assert.Equal("false", header.GetAttribute("aria-expanded"));
    }

    // #5844 open question 5, resolved: a slot loaded for edit with an EXISTING cover opens Оформлення
    // already expanded — a host there to change the image should not land on a collapsed section
    // hiding it.
    [Fact]
    public void AppearanceAccordion_DefaultsOpen_InEditMode_WhenCoverAlreadyExists()
    {
        var id = Guid.NewGuid();
        var start = new DateTimeOffset(2026, 3, 1, 9, 0, 0, TimeSpan.Zero);
        _scheduleClient.SlotForEdit = new SlotEditDto(
            id, "Morning Flow", start, start.AddHours(1), 12, null, "Yin", null, "Draft",
            CoverImageUrl: "/media/covers/morning-flow.jpg");

        var cut = RenderEditPage(id);

        cut.WaitForAssertion(() =>
        {
            var header = cut.FindAll("button.fac-head").First(b => b.TextContent.Contains("Appearance"));
            Assert.Equal("true", header.GetAttribute("aria-expanded"));
        });
    }

    // #5606 — the separate «Назва» field is retired: the class name now lives in FlowCreatePanel's own
    // header (an <h1> by default; TitleEditable swaps it for an editable input while the pencil is open,
    // then reverts once committed). Reading it OUTSIDE an active edit is always the plain header text.
    private static string TitleValue(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
        => cut.Find("h1.flow-create-title").TextContent.Trim();

    // #5606 — sets the class name via the header's own pencil-edit affordance (the mechanism that
    // replaced the retired «Назва» field): opens the inline editor, types the value, commits on blur —
    // the exact interaction path #3304's ownership rule (OnTitleInput, via OnPanelTitleChanged) expects.
    private static void SetTitle(
        IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string value)
    {
        cut.Find("button.flow-create-title-edit").Click();
        var input = cut.Find("input.flow-create-title-input");
        input.Input(value);
        // Enter commits (same as blur) — re-finding the element rather than reusing the reference
        // above, since Input() can trigger a re-render that detaches the earlier bUnit element handle.
        cut.Find("input.flow-create-title-input").KeyDown("Enter");
    }

    // TS-001 (#5844 follow-up) — Місткість is a real stepper now ("− N +"), replacing the narrow typed
    // override input this helper used to drive via oninput. Drives the +/- buttons one click at a time
    // toward the target, stopping early if the ceiling (SelectedHallCapacity) disables the "+" button
    // first — exactly the clamp a caller passing an over-ceiling target (e.g. "999") is testing for.
    private static void SetCapacityOverride(
        IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string value)
    {
        var target = int.Parse(value, CultureInfo.InvariantCulture);
        while (int.Parse(CapacityValue(cut), CultureInfo.InvariantCulture) is var current && current != target)
        {
            var buttons = cut.FindAll("button.flow-stepper__key");
            var button = current < target ? buttons[1] : buttons[0]; // [0] = "−", [1] = "+"
            if (button.HasAttribute("disabled")) return; // clamped at the hall's own ceiling/floor
            button.Click();
        }
    }

    private static string CapacityValue(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
        => cut.Find(".flow-stepper__value").TextContent.Trim();

    // TS-001 (#5844 follow-up) — Дисципліна/Простір/Викладач render through OptionPicker now, not a
    // native <select>. Presentation depends on live option count (Static ≤1 / Inline 2–12 / Sheet
    // >12), so this helper handles all three: promote a Static field via its "Change" link, then
    // click the matching chip (Inline) or open the Sheet trigger and click the matching list row.
    // Scoped to the .op-field whose OWN label contains fieldLabel, so two OptionPickers on the same
    // page never collide (e.g. Простір/Викладач share a row).
    private static void PickOption(
        IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string fieldLabel, string optionText)
    {
        var opField = cut.FindAll(".op-label").First(l => l.TextContent.Contains(fieldLabel)).ParentElement!;

        var changeLink = opField.QuerySelector(".op-static-link");
        if (changeLink is not null)
        {
            changeLink.Click();
            opField = cut.FindAll(".op-label").First(l => l.TextContent.Contains(fieldLabel)).ParentElement!;
        }

        var chip = opField.QuerySelectorAll(".opt-chip").FirstOrDefault(c => c.TextContent.Contains(optionText));
        if (chip is not null)
        {
            chip.Click();
            return;
        }

        var trigger = opField.QuerySelector(".op-sheet-trigger");
        Assert.NotNull(trigger);
        trigger!.Click();
        var opt = opField.QuerySelectorAll(".op-sheet-opt button").First(b => b.TextContent.Contains(optionText));
        opt.Click();
    }

    // Тип події always has exactly 4 options (class/series/masterclass/individual), so OptionPicker's Auto
    // resolution always renders it as an Inline segmented control — never Static, never Sheet.
    private static readonly Dictionary<string, string> TypeChipLabels = new()
    {
        ["class"] = "Class",
        ["series"] = "Class series",
        ["masterclass"] = "Masterclass",
    };

    private static IElement TypeOpField(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        cut.FindAll(".op-label").First(l => l.TextContent.Contains("Event type")).ParentElement!;

    private static void SelectType(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string type)
    {
        var opField = TypeOpField(cut);
        var chip = opField.QuerySelectorAll(".opt-chip").First(c => c.TextContent.Trim() == TypeChipLabels[type]);
        chip.Click();
    }

    private static string SelectedType(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        var opField = TypeOpField(cut);
        var selected = opField.QuerySelector(".opt-chip--sel");
        return selected is null
            ? string.Empty
            // Exact match, not Contains: "Class" is a substring of "Class series", so a substring
            // check picked "class" for a chip actually labelled "Class series" (dictionary enumeration
            // order happened to check "class" first) — measured live as this test's own failure.
            : TypeChipLabels.First(kv => selected.TextContent.Trim() == kv.Value).Key;
    }

    private static void SelectDiscipline(
        IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string discipline = "Ashtanga Mysore")
        => PickOption(cut, "Discipline", discipline);

    // #2534 — a class happens somewhere, so saving needs a space just as it needs a practice.
    private static readonly Dictionary<Guid, string> SpaceLabels = new()
    {
        [FakeScheduleAdminClient.DefaultSpaceId] = "Простір студії",
        [FakeScheduleAdminClient.HathaOnlySpaceId] = "Хатха-зал",
        [FakeScheduleAdminClient.PhotographedSpaceId] = "Зал «Сакура»",
    };

    private static void SelectSpace(
        IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, Guid? spaceId = null)
        => PickOption(cut, "Space", SpaceLabels[spaceId ?? FakeScheduleAdminClient.DefaultSpaceId]);

    // #3261 — a class is taught by someone, so saving needs an instructor just as it needs a practice
    // and a space. Unlike a space, a studio CAN genuinely have no instructors yet (nothing seeds one),
    // which is why the fake has a NoInstructors switch and the page has an add-one affordance.
    // Only ever exercised against the single seeded roster entry ("Олена Ковальчук") — no test in this
    // file passes a second instructor, so instructorId only asserts the caller expected the default.
    private static void SelectInstructor(
        IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, Guid? instructorId = null)
    {
        Assert.True(instructorId is null || instructorId == FakeStudioInstructorClient.DefaultInstructorId,
            "SelectInstructor only knows the default seeded roster entry's label — extend PickOption's caller if a test needs a second one.");
        PickOption(cut, "Teacher", "Олена Ковальчук");
    }

    // #5844 — Учасники/Оформлення render inside a FlowAccordion, collapsed by default in create mode
    // (their ChildContent doesn't render at all while collapsed, not merely hidden — component-canon
    // §4a's Editing-surface accordion entry). Expands the accordion whose header text contains
    // labelSubstring, no-op if it's already open. Matches on the ENGLISH default resource text
    // ("Participants"/"Appearance") the same way every other assertion in this file already does.
    private static void ExpandAccordion(
        IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string labelSubstring)
    {
        var header = cut.FindAll("button.fac-head")
            .First(b => b.TextContent.Contains(labelSubstring, StringComparison.OrdinalIgnoreCase));
        if (header.GetAttribute("aria-expanded") == "false")
            header.Click();
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(string? type = null, Guid? actorId = null)
    {
        if (type is not null)
        {
            var nav = Services.GetRequiredService<NavigationManager>();
            nav.NavigateTo($"/admin/schedule/new?type={type}");
        }

        // Renders as a Host (#2778): the page gates series/masterclass on the ACTIVE facet, so put the
        // Host hat on — otherwise the default (Student) facet coerces every type to a single class and
        // trips the space-onboarding gate a Host never sees.
        ViewAs(AppFacet.Host);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Admin"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim("tenant_id", _tenantId.ToString())
        ], "test"));
        if (actorId is { } actor)
            ((ClaimsIdentity)user.Identity!).AddClaim(new Claim("platform_actor_id", actor.ToString()));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateSlotPage>());
    }

    // #3261 — the tenant's instructor roster behind the required Викладач select.
    private sealed class FakeStudioInstructorClient : IStudioInstructorClient
    {
        public static readonly Guid DefaultInstructorId = Guid.NewGuid();

        // A studio with nobody on the roster yet — the state that must offer «add a teacher» rather
        // than leave a required field permanently un-fillable.
        public bool NoInstructors { get; set; }

        // #5871 — the default roster entry's linked platform actor, null by default (an unlinked
        // placeholder row, same as a fresh `CreateAsync`). Дисципліна's instructor-scoped lookup reads
        // this to resolve `IPractitionerClient.GetOwnProfileAsync`; tests that need the selected
        // instructor's OWN disciplines to show set it to a real id.
        public Guid? DefaultInstructorLinkedActorId { get; set; }

        public Task<StudioInstructorDto> CreateAsync(TenantId tenantId, string displayName, string? avatarUrl, CancellationToken cancellationToken)
            => Task.FromResult(new StudioInstructorDto(Guid.NewGuid(), displayName, null, avatarUrl));

        public Task<IReadOnlyList<FlowOS.Modules.Scheduling.Application.Queries.StudioLeaderDto>> GetLeadersAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<StudioInstructorDto> CreateWithPhoneAsync(TenantId tenantId, string displayName, string? phone, CancellationToken ct) => throw new NotSupportedException();
        public Task UpdateAsync(TenantId tenantId, Guid instructorId, string displayName, string? phone, CancellationToken ct) => throw new NotSupportedException();
        public Task SetShowOnPublicPageAsync(TenantId tenantId, Guid instructorId, bool show, CancellationToken ct) => throw new NotSupportedException();
        public Task ArchiveAsync(TenantId tenantId, Guid instructorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> ReplaceFutureClassesAsync(TenantId tenantId, Guid fromInstructorId, Guid toInstructorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructorDto>> GetInstructorsAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudioInstructorDto>>(NoInstructors
                ? []
                : [new StudioInstructorDto(DefaultInstructorId, "Олена Ковальчук", DefaultInstructorLinkedActorId)]);

        public Task<string> UploadInstructorAvatarAsync(Guid tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
            => Task.FromResult("/media/fake-avatar");

        public Task DeleteAsync(TenantId tenantId, Guid instructorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class RecordingSlotPlaceClient : ISlotPlaceClient
    {
        public List<(ScheduleSlotId SlotId, PlatformActorId Actor, string? Location, FlowOS.BuildingBlocks.Domain.Geo.GeoCoordinates? Geo)> Calls { get; } = [];

        public Task<ScheduleSlotDto> SetPlaceAsync(
            ScheduleSlotId slotId, PlatformActorId requestingActorId, string? location, FlowOS.BuildingBlocks.Domain.Geo.GeoCoordinates? geoLocation, CancellationToken cancellationToken)
        {
            Calls.Add((slotId, requestingActorId, location, geoLocation));
            return Task.FromResult<ScheduleSlotDto>(null!);
        }
    }

    private sealed class FakeScheduleAdminClient : IScheduleAdminClient
    {

        // #4338 — the import wizard has its own component tests with their own fake; these two exist so
        // this fake still satisfies the interface, and are never exercised from this page.
        public Task<ScheduleImportResult> ParseIcsImportAsync(TenantId tenantId, string icsText, string studioTimeZoneId, DateOnly from, DateOnly until, int defaultCapacity, string? defaultDiscipline, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ScheduleImportResult> ParseImportAsync(TenantId tenantId, string rawInput, CancellationToken cancellationToken)
            => Task.FromResult(new ScheduleImportResult([]));

        public Task<IReadOnlyList<ScheduleImportConfirmRowResult>> ConfirmImportAsync(
            IReadOnlyList<ScheduleImportConfirmRow> rows, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ScheduleImportConfirmRowResult>>([]);
        public bool ThrowOnCreate { get; set; }

        // #2763 — a Teacher with no onboarded space yet must be gated to CreateHallPage first.
        public bool NoHalls { get; set; }

        public Task<IReadOnlyList<ScheduleSlotDto>> GetSlotsInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => Task.FromResult<IReadOnlyList<ScheduleSlotDto>>([]);

        public Task<PagedResult<ScheduleSlotDto>> GetSlotsAsync(
            TenantId tenantId, int page, int pageSize, CancellationToken cancellationToken)
            => Task.FromResult(new PagedResult<ScheduleSlotDto>([], 0, page, pageSize));

        // #2534 — every studio has a space (created with the studio), so an empty list is not a leaner
        // fixture, it is an impossible one: the form could never satisfy the rule it now enforces.
        // The second space declares only Hatha, which is what the mismatch hint fires on.
        public static readonly Guid DefaultSpaceId = Guid.NewGuid();
        public static readonly Guid HathaOnlySpaceId = Guid.NewGuid();
        // #3304 — a space WITH a photo, so the inherited-cover state has a fixture to reach. The default
        // space deliberately keeps its null photo: it is the control for "no cover and no hall photo",
        // the only case where the icon placeholder is still the right answer.
        public static readonly Guid PhotographedSpaceId = Guid.NewGuid();
        public const string PhotographedSpacePhoto = "/media/halls/sakura.jpg";

        public Task<IReadOnlyList<HallDto>> GetHallsAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HallDto>>(NoHalls
            ?
            []
            :
            [
                new HallDto(DefaultSpaceId, "Простір студії", 20, null, null, []),
                new HallDto(HathaOnlySpaceId, "Хатха-зал", 20, null, null, ["Hatha"]),
                new HallDto(PhotographedSpaceId, "Зал «Сакура»", 20, null, PhotographedSpacePhoto, []),
            ]);

        public int LastCapacity { get; private set; }
        public string? LastDiscipline { get; private set; }
        // #3261 — the instructor the form carried into the save; asserted by the required-field tests.
        public Guid? LastInstructorId { get; private set; }
        public long? LastPriceKopecks { get; private set; }
        public string? LastDescription { get; private set; }
        public string? LastCoverImageUrl { get; private set; }
        public bool CreateCalled { get; private set; }
        public Guid? LastSlotId { get; private set; }
        // #3330 — the type the create/edit page carried into the save call.
        public ScheduleEventType? LastCreateEventType { get; private set; }
        public DateTimeOffset? LastCreateStartUtc { get; private set; }
        public DateTimeOffset? LastCreateEndUtc { get; private set; }
        public ScheduleEventType? LastUpdateEventType { get; private set; }

        // #2095 — the URL UploadSlotCoverImageAsync returns for any upload in this fake.
        public string UploadedCoverImageUrl { get; set; } = "/media/uploaded-cover";
        public bool UploadCalled { get; private set; }

        public Task<string> UploadSlotCoverImageAsync(
            TenantId tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
        {
            UploadCalled = true;
            return Task.FromResult(UploadedCoverImageUrl);
        }

        public bool SeriesCreated { get; private set; }
        public RecurrenceFrequency? LastSeriesFrequency { get; private set; }
        public int? LastSeriesCount { get; private set; }
        public DateTimeOffset? LastSeriesUntil { get; private set; }
        public DateTimeOffset LastSeriesStart { get; private set; }

        public bool? LastOpenForBooking { get; private set; }
        // #5357 — the actor the create call carried in, so a component test can catch the class of bug
        // this issue reported: a page that never threads the current practitioner's id into the client
        // at all, which no assertion on discipline/instructor/price would ever have noticed.
        public PlatformActorId? LastCreatedByActorId { get; private set; }
        public PlatformActorId? LastSeriesCreatedByActorId { get; private set; }

        public bool LastByInvitation { get; private set; }
        public ClassFormat LastFormat { get; private set; }
        public ClassFormat LastSeriesFormat { get; private set; }
        public string? LastSeriesMeetingLink { get; private set; }
        public Guid? LastSeriesHallId { get; private set; }
        public string? LastMeetingLink { get; private set; }
        public string? CreateErrorKey { get; set; }
        public Guid? LastHallId { get; private set; }

        public bool DraftCalled { get; private set; }
        public string? LastDraftTitle { get; private set; }
        public Guid? LastDraftHallId { get; private set; }
        public ClassFormat LastDraftFormat { get; private set; }
        public string? LastDraftMeetingLink { get; private set; }
        public long? LastDraftPriceKopecks { get; private set; }
        public TenantId? LastDraftTenant { get; private set; }
        public PlannedLeasedHall? LastDraftRentedHall { get; private set; }
        public FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? LastDraftTerms { get; private set; }
        public FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? LastVenuelessTerms { get; private set; }
        public FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? LastVenuelessSeriesTerms { get; private set; }
        public PlatformActorId? LastDraftActor { get; private set; }
        public string? LastDraftDiscipline { get; private set; }

        public bool SeriesDraftCalled { get; private set; }
        public int? LastSeriesDraftCount { get; private set; }
        public TenantId? LastSeriesDraftTenant { get; private set; }
        public PlatformActorId? LastSeriesDraftActor { get; private set; }

        public Task<IReadOnlyList<Guid>> CreateSlotSeriesDraftAsync(TenantId? tenantId, string title, PlatformActorId? createdByActorId, DateTimeOffset startUtc, DateTimeOffset endUtc, FlowOS.Modules.Scheduling.Domain.ValueObjects.RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, int? capacity, string? discipline, Guid? hallId, Guid? instructorId, long? priceKopecks, string? description, ClassFormat format, string? meetingLink, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, bool confidential = false)
        {
            SeriesDraftCalled = true;
            LastSeriesDraftCount = explicitStartsUtc?.Count ?? occurrenceCount;
            LastSeriesDraftTenant = tenantId;
            LastSeriesDraftActor = createdByActorId;
            return Task.FromResult<IReadOnlyList<Guid>>([Guid.NewGuid()]);
        }

        public Task<Guid> CreateSlotDraftAsync(TenantId? tenantId, string title, PlatformActorId? createdByActorId, DateTimeOffset? startUtc, DateTimeOffset? endUtc, int? capacity, string? discipline, Guid? hallId, Guid? instructorId, long? priceKopecks, string? description, ClassFormat format, string? meetingLink, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, bool confidential = false, FlowOS.Modules.Scheduling.Domain.ValueObjects.PlannedLeasedHall? rentedHall = null)
        {
            DraftCalled = true;
            RentedSequence.Add("draft");
            LastDraftTenant = tenantId;
            LastDraftRentedHall = rentedHall;
            LastDraftTerms = paymentTerms;
            LastDraftActor = createdByActorId;
            LastDraftTitle = title;
            LastDraftDiscipline = discipline;
            LastDraftHallId = hallId;
            LastDraftFormat = format;
            LastDraftMeetingLink = meetingLink;
            LastDraftPriceKopecks = priceKopecks;
            LastDraftId = Guid.NewGuid();
            return Task.FromResult(LastDraftId.Value);
        }

        public Task<ScheduleSlotDto> CreateSlotAsync(
            TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc,
            int capacity, Guid? hallId, string? discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken,
            ScheduleEventType eventType = ScheduleEventType.Class, bool openForBooking = true, PlatformActorId? createdByActorId = null, bool byInvitation = false, ClassFormat format = ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, bool confidential = false)
        {
            if (CreateErrorKey is not null)
                throw new InvalidOperationException(CreateErrorKey);

            if (ThrowOnCreate)
                throw new InvalidOperationException("Unexpected error occurred.");

            CreateCalled = true;
            LastFormat = format;
            LastMeetingLink = meetingLink;
            LastHallId = hallId;
            LastCapacity = capacity;
            LastDiscipline = discipline;
            LastInstructorId = instructorId;
            LastPriceKopecks = priceKopecks;
            LastDescription = description;
            LastCoverImageUrl = coverImageUrl;
            LastSlotId = Guid.NewGuid();
            LastCreateEventType = eventType;
            LastCreateStartUtc = startUtc;
            LastCreateEndUtc = endUtc;
            LastOpenForBooking = openForBooking;
            LastCreatedByActorId = createdByActorId;
            LastByInvitation = byInvitation;

            return Task.FromResult(new ScheduleSlotDto(
                LastSlotId.Value, title, startUtc, endUtc, capacity, openForBooking ? "BookingOpen" : "Draft", eventType.ToString()));
        }

        // #7431 — the null-tenant creates the wizard's «особисто» path calls: the actor, the address and the shape are what the page decides.
        public bool VenuelessCalled { get; private set; }
        public PlatformActorId? LastVenuelessActor { get; private set; }
        public string? LastVenuelessLocation { get; private set; }
        public ClassFormat LastVenuelessFormat { get; private set; }
        public bool VenuelessSeriesCalled { get; private set; }
        public int? LastVenuelessSeriesCount { get; private set; }
        public string? LastVenuelessSeriesLocation { get; private set; }

        public Task<IReadOnlyList<ScheduleSlotDto>> CreateVenuelessSeriesAsync(PlatformActorId createdByActorId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, FlowOS.Modules.Scheduling.Domain.ValueObjects.RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount, string discipline, string? location, FlowOS.BuildingBlocks.Domain.Geo.GeoCoordinates? geoLocation, long? priceKopecks, string? description, CancellationToken ct, ClassFormat format = ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, bool confidential = false)
        {
            VenuelessSeriesCalled = true;
            LastVenuelessSeriesTerms = paymentTerms;
            LastVenuelessActor = createdByActorId;
            LastVenuelessSeriesCount = explicitStartsUtc?.Count ?? occurrenceCount;
            LastVenuelessSeriesLocation = location;
            return Task.FromResult<IReadOnlyList<ScheduleSlotDto>>([new ScheduleSlotDto(Guid.NewGuid(), title, startUtc, endUtc, capacity, "BookingOpen", ScheduleEventType.Series.ToString())]);
        }

        public Task<ScheduleSlotDto> CreateVenuelessSlotAsync(PlatformActorId createdByActorId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, string discipline, string? location, FlowOS.BuildingBlocks.Domain.Geo.GeoCoordinates? geoLocation, long? priceKopecks, string? description, CancellationToken cancellationToken, ScheduleEventType eventType = ScheduleEventType.Class, bool byInvitation = false, ClassFormat format = ClassFormat.InPerson, string? meetingLink = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.PaymentTerms? paymentTerms = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, bool confidential = false)
        {
            VenuelessCalled = true;
            LastVenuelessTerms = paymentTerms;
            LastVenuelessActor = createdByActorId;
            LastVenuelessLocation = location;
            LastVenuelessFormat = format;
            return Task.FromResult(new ScheduleSlotDto(Guid.NewGuid(), title, startUtc, endUtc, capacity, "BookingOpen", eventType.ToString()));
        }

        // #6523 — the venue-less manage page's own client calls, this page's edit route never calls.
        public Task<SlotEditDto?> GetVenuelessSlotForEditAsync(PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken)
        {
            VenuelessReads++;
            return Task.FromResult(VenuelessSlotForEdit);
        }

        // #11720 — «Дублювати» of the person's own class: the person-scoped read the clone falls back to when the tenant-scoped one finds nothing.
        public SlotEditDto? VenuelessSlotForEdit { get; set; }
        public int VenuelessReads { get; private set; }
        public Task<SeriesEditResult> UpdateSlotSeriesAsync(TenantId tenantId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, Guid? hallId, string? discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, bool? confidential = null)
        {
            SeriesCalled = true;
            LastSeriesSlotId = slotId;
            LastSeriesStartUtc = startUtc;
            LastSeriesTitle = title;
            return Task.FromResult(SeriesResult ?? new SeriesEditResult(new ScheduleSlotDto(slotId, title, startUtc, endUtc, capacity, "BookingOpen"), [], []));
        }

        public bool SeriesCalled { get; private set; }
        public Guid LastSeriesSlotId { get; private set; }
        public DateTimeOffset LastSeriesStartUtc { get; private set; }
        public string? LastSeriesTitle { get; private set; }
        public SeriesEditResult? SeriesResult { get; set; }

        public Task<ScheduleSlotDto> UpdateVenuelessSlotAsync(PlatformActorId actorId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity, string discipline, long? priceKopecks, string? description, CancellationToken cancellationToken, bool? confidential = null)
            => throw new NotSupportedException();
        public Task<ScheduleSlotDto> PauseSlotAsync(TenantId tenantId, Guid slotId, DateTimeOffset resumeAtUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> ResumeSlotAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ScheduleSlotDto> CancelVenuelessSlotAsync(PlatformActorId actorId, Guid slotId, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<ScheduleSlotDto>> CreateSlotSeriesAsync(
            TenantId tenantId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc, int capacity,
            RecurrenceFrequency frequency, DateTimeOffset? untilUtc, int? occurrenceCount,
            Guid? hallId, string? discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken, bool openForBooking = true, PlatformActorId? createdByActorId = null, ClassFormat format = ClassFormat.InPerson, string? meetingLink = null, IReadOnlyList<DateTimeOffset>? explicitStartsUtc = null, FlowOS.Modules.Scheduling.Domain.ValueObjects.MinBookingsRule? minBookings = null, bool confidential = false)
        {
            SeriesCreated = true;
            LastSeriesFormat = format;
            LastSeriesMeetingLink = meetingLink;
            LastSeriesHallId = hallId;
            LastInstructorId = instructorId;
            LastSeriesFrequency = frequency;
            LastSeriesCount = occurrenceCount;
            LastSeriesUntil = untilUtc;
            LastSeriesStart = startUtc;
            LastDiscipline = discipline;
            LastPriceKopecks = priceKopecks;
            LastDescription = description;
            LastCoverImageUrl = coverImageUrl;
            LastOpenForBooking = openForBooking;
            LastSeriesCreatedByActorId = createdByActorId;

            var count = occurrenceCount ?? 4;
            var slots = Enumerable.Range(0, count)
                .Select(i => new ScheduleSlotDto(Guid.NewGuid(), title, startUtc.AddDays(7 * i), endUtc.AddDays(7 * i), capacity, openForBooking ? "BookingOpen" : "Draft"))
                .ToList();
            return Task.FromResult<IReadOnlyList<ScheduleSlotDto>>(slots);
        }

        // #7431 / D21-O4 — the three calls a personal class in a rented hall makes, in order: the tenant-less draft, its placement in the studio's hall, its opening under the studio.
        public Guid? LastDraftId { get; private set; }
        public List<string> RentedSequence { get; } = [];
        public (PlatformActorId Actor, Guid Slot, TenantId Studio, Guid Hall)? Placed { get; private set; }
        public (TenantId Tenant, Guid Slot)? Opened { get; private set; }          // the STUDIO's door: a personal class must never use it
        public (PlatformActorId Actor, Guid Slot)? OpenedOwn { get; private set; }  // her own door
        public List<Guid> Discarded { get; } = [];
        public string? PlaceFailureKey { get; set; }
        public string? OpenOwnFailureKey { get; set; }

        public Task<ScheduleSlotDto> PlaceDraftInLeasedHallAsync(PlatformActorId actorId, Guid slotId, TenantId studioTenantId, Guid hallId, CancellationToken ct)
        {
            RentedSequence.Add("place");
            if (PlaceFailureKey is not null)
                throw new InvalidOperationException(PlaceFailureKey);

            Placed = (actorId, slotId, studioTenantId, hallId);
            return Task.FromResult(new ScheduleSlotDto(slotId, "t", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(1), 1, "Draft", "Class"));
        }

        public Task<ScheduleSlotDto> OpenOwnSlotAsync(PlatformActorId actorId, Guid slotId, CancellationToken ct)
        {
            RentedSequence.Add("open-own");
            if (OpenOwnFailureKey is not null)
                throw new InvalidOperationException(OpenOwnFailureKey);

            OpenedOwn = (actorId, slotId);
            return Task.FromResult(new ScheduleSlotDto(slotId, "t", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(1), 1, "BookingOpen", "Class"));
        }

        public List<(TenantId? Tenant, PlatformActorId? Actor, Guid Slot)> DeletedDrafts { get; } = [];

        public Task DeleteDraftAsync(TenantId? tenantId, PlatformActorId? actorId, Guid slotId, CancellationToken ct)
        {
            DeletedDrafts.Add((tenantId, actorId, slotId));
            return Task.CompletedTask;
        }

        public Task DiscardOwnDraftAsync(PlatformActorId actorId, Guid slotId, CancellationToken ct)
        {
            RentedSequence.Add("discard");
            Discarded.Add(slotId);
            return Task.CompletedTask;
        }

        public Task<ScheduleSlotDto> OpenSlotAsync(
            TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
        {
            RentedSequence.Add("open");
            Opened = (tenantId, slotId);
            return Task.FromResult(new ScheduleSlotDto(slotId, "t", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow.AddHours(1), 1, "BookingOpen", "Class"));
        }

        // ── Edit (#2173) ────────────────────────────────────────────────
        public SlotEditDto? SlotForEdit { get; set; }
        public ClassAvailabilityDto? Availability { get; set; }

        public bool UpdateCalled { get; private set; }
        // #3750 — the fake captured title, capacity, hall, discipline and price, but never the INSTANTS.
        // That gap is why no component test could have caught a form that loads a time and saves a
        // different one: the one value the bug moves was the one value nothing looked at.
        public DateTimeOffset LastUpdateStartUtc { get; private set; }
        public DateTimeOffset LastUpdateEndUtc { get; private set; }
        public Guid? LastUpdateSlotId { get; private set; }
        public string? LastUpdateTitle { get; private set; }
        public int LastUpdateCapacity { get; private set; }
        public Guid? LastUpdateHallId { get; private set; }
        public string? LastUpdateDiscipline { get; private set; }
        public Guid? LastUpdateInstructorId { get; private set; }
        public long? LastUpdatePriceKopecks { get; private set; }
        public string? LastUpdateDescription { get; private set; }
        public string? LastUpdateCoverImageUrl { get; private set; }

        public bool CancelCalled { get; private set; }
        public Guid? LastCancelSlotId { get; private set; }
        public string? LastCancelReason { get; private set; }

        public Task<SlotEditDto?> GetSlotForEditAsync(
            TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult(SlotForEdit);

        public Task<ScheduleSlotDto> UpdateSlotAsync(
            TenantId tenantId, Guid slotId, string title, DateTimeOffset startUtc, DateTimeOffset endUtc,
            int capacity, Guid? hallId, string? discipline, Guid? instructorId, long? priceKopecks, string? description, string? coverImageUrl, CancellationToken cancellationToken,
            ScheduleEventType? eventType = null, FlowOS.Modules.Scheduling.Application.Commands.MinBookingsEdit? minBookings = null, bool? confidential = null)
        {
            UpdateCalled = true;
            LastUpdateStartUtc = startUtc;
            LastUpdateEndUtc = endUtc;
            LastUpdateInstructorId = instructorId;
            LastUpdateSlotId = slotId;
            LastUpdateTitle = title;
            LastUpdateCapacity = capacity;
            LastUpdateHallId = hallId;
            LastUpdateDiscipline = discipline;
            LastUpdatePriceKopecks = priceKopecks;
            LastUpdateDescription = description;
            LastUpdateCoverImageUrl = coverImageUrl;
            LastUpdateEventType = eventType;
            return Task.FromResult(new ScheduleSlotDto(slotId, title, startUtc, endUtc, capacity, "Draft", (eventType ?? ScheduleEventType.Class).ToString()));
        }

        // #8251 (EditOverviewFeed) — what «Зберегти» sent for the feed switch; the edit sends it only when it changed.
        public List<(Guid SlotId, bool Include)> FeedCalls { get; } = [];

        public Task<ScheduleSlotDto> SetSlotIncludeInPublicFeedAsync(TenantId tenantId, Guid slotId, bool includeInPublicFeed, CancellationToken ct)
        {
            FeedCalls.Add((slotId, includeInPublicFeed));
            return Task.FromResult(new ScheduleSlotDto(slotId, "x", new DateTimeOffset(2031, 3, 12, 17, 0, 0, TimeSpan.Zero), new DateTimeOffset(2031, 3, 12, 18, 0, 0, TimeSpan.Zero), 1, "BookingOpen", "Class", IncludeInPublicFeed: includeInPublicFeed));
        }

        public Task<ScheduleSlotDto> CancelSlotAsync(
            TenantId tenantId, Guid slotId, string reasonCode, CancellationToken cancellationToken)
        {
            CancelCalled = true;
            LastCancelSlotId = slotId;
            LastCancelReason = reasonCode;
            return Task.FromResult(new ScheduleSlotDto(slotId, "Cancelled", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, 0, "Cancelled"));
        }

        public Task<ClassAvailabilityDto?> GetAvailabilityAsync(
            TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult(Availability);

        public Task<bool> HasPractitionerUnavailableConflictAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult(false);
        public Task<SlotHostDetailDto?> GetSlotHostDetailAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => Task.FromResult<SlotHostDetailDto?>(null);
    }

    // #3416 — records what the host's settlement choice actually wrote. Every other member throws: this
    // page must not reach for anything else, and a silent no-op would let it.
    private sealed class RecordingHostPaymentClient : IHostPaymentClient
    {

        // #6424 — this page has no T2P surface, so these must throw like every other unrelated member here.
        public Task<bool> HasTerminalRailAsync(Guid tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<HostTerminalChargeResult> StartTerminalChargeAsync(
            Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description,
            string callbackUrlBase, string? returnUrlBase, string? clientDisplayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<HostTerminalRefundResult> StartTerminalRefundAsync(
            Guid tenantId, Guid paymentId, string reason, string callbackUrlBase, string? returnUrlBase, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<string?> GetTerminalChargeStatusAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public List<(Guid ClientId, string OrderId, long AmountKopecks, string? DisplayName)> Comps { get; } = [];
        public List<(Guid ClientId, string OrderId, long AmountKopecks, string Method)> Offline { get; } = [];
        public Exception? ThrowOnRecord { get; set; }

        public Task<Guid> RecordCompAsync(Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description, string? clientDisplayName, CancellationToken cancellationToken)
        {
            if (ThrowOnRecord is not null) throw ThrowOnRecord;
            Comps.Add((clientId, orderId, amountKopecks, clientDisplayName));
            return Task.FromResult(Guid.NewGuid());
        }
        public Task<IReadOnlyList<HostDebtView>> GetOutstandingInWindowAsync(Guid tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostDebtView>>([]);

        public Task<IReadOnlyList<HostCreditView>> GetOverSettledAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HostCreditView>>([]);

        public Task<Guid> RecordOfflineAsync(Guid tenantId, Guid clientId, string orderId, long amountKopecks, string description, string method, string? clientDisplayName, CancellationToken cancellationToken)
        {
            if (ThrowOnRecord is not null) throw ThrowOnRecord;
            Offline.Add((clientId, orderId, amountKopecks, method));
            return Task.FromResult(Guid.NewGuid());
        }

        public Task<IReadOnlyList<HostPaymentView>> GetPendingAsync(Guid tenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<HostPaymentView>> GetInWindowAsync(Guid tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<HostPaymentView?> GetAsync(Guid tenantId, Guid paymentId, PlatformActorId viewer, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PaymentDto?> GetStatusAsync(Guid tenantId, Guid paymentId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task AcceptAsync(Guid tenantId, Guid paymentId, string method, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task RefundManuallyAsync(Guid tenantId, Guid paymentId, string reason, string actorId,
            string providerTransactionReference, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task RecordRefundAsync(
            Guid tenantId, Guid orderId, long amountKopecks, string reason, string actorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task RemindAsync(Guid tenantId, string subjectRef, FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId requestedBy, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<HostSettleRefund> SettleRefundAsync(
            Guid tenantId, Guid paymentId, long? amountKopecks, string reason, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FakeBookingAdminClient : IBookingAdminClient
    {
        // #4344/#5621 — production's own window, not a convenient one: a stub returning Zero would let
        // every fixture keep its cancel key and hide the gate this suite is meant to exercise.
        public Task<TimeSpan> GetCancellationWindowAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult(TimeSpan.FromHours(24));

        public List<(Guid ClientId, Guid SlotId, int SlotCapacity)> Bookings { get; } = [];

        // ClientIds that should fail booking (e.g. duplicate / class full) — the slot must survive.
        public HashSet<Guid> FailFor { get; } = [];

        // #3416 — the id of the booking each client got, so a test can ask whether the settlement was
        // recorded against THAT booking's order rather than against some order id it made up itself.
        public Dictionary<Guid, Guid> BookingIdsByClient { get; } = [];

        public Task<BookingDto> CreateBookingAsync(
            TenantId tenantId, Guid clientId, Guid slotId, int slotCapacity, CancellationToken cancellationToken)
        {
            if (FailFor.Contains(clientId))
                throw new InvalidOperationException("booking.duplicate_active_booking");

            Bookings.Add((clientId, slotId, slotCapacity));
            var bookingId = Guid.NewGuid();
            BookingIdsByClient[clientId] = bookingId;
            return Task.FromResult(new BookingDto(
                bookingId, FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.Client, clientId, slotId, "Confirmed", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null));
        }

        public Task<IReadOnlyList<BookingDto>> GetSlotBookingsAsync(TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<TenantBookingView>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => Task.FromResult<IReadOnlyList<TenantBookingView>>([]);
        public Task<IReadOnlyList<FlowOS.Web.Booking.TenantBookingView>> GetForTeacherInWindowAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId teacherActorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Booking.TenantBookingView>>([]);

        public Task<FlowOS.Web.Booking.VenuelessCancelEligibility> GetVenuelessCancelEligibilityAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid slotId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task CancelVenuelessBookingAsync(FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId actorId, Guid bookingId, Guid slotId, string reasonCode, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<BookingDto> CancelBookingWithReasonAsync(TenantId tenantId, Guid bookingId, string reasonCode, CancellationToken ct) => throw new NotSupportedException();

        public Task<PagedResult<BookingDto>> GetClientBookingsAsync(
            TenantId tenantId, Guid clientId, int page, int pageSize, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClassAvailabilityDto?> GetSlotAvailabilityAsync(
            TenantId tenantId, Guid slotId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FakeCrmAdminClient : ICrmAdminClient
    {
        public Dictionary<Guid, IReadOnlyList<ClientDto>> ClientsByTenant { get; } = [];

        public Task<PagedResult<ClientDto>> SearchClientsAsync(
            TenantId tenantId, string? searchTerm, int page, int pageSize, CancellationToken cancellationToken)
        {
            ClientsByTenant.TryGetValue(tenantId.Value, out var clients);
            clients ??= [];
            return Task.FromResult(new PagedResult<ClientDto>(clients, clients.Count, page, pageSize));
        }

        public Task<ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => Task.FromResult(ClientsByTenant.TryGetValue(tenantId.Value, out var clients) ? clients.FirstOrDefault(c => c.Id == clientId) : null);

        public Task<IReadOnlyList<ClientDto>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<ClientDto>>([]);
        public Task<ClientCardModel?> GetClientCardAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> CreateClientAsync(TenantId tenantId, string firstName, string lastName, string? email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> CreateAnonymousVisitorAsync(TenantId tenantId, string? displayLabel, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> UpdateClientAsync(TenantId tenantId, Guid clientId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> InactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<ClientDto> ReactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<MergeCandidates> GetMergeCandidatesAsync(TenantId tenantId, Guid startedFrom, string? searchTerm, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ClientDto> MergeClientsAsync(TenantId tenantId, Guid survivorId, Guid retiredId, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<ClientDto> SetClientNoteAsync(TenantId tenantId, Guid clientId, string? note, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<string> InviteClientAsStudentAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClientDto?> GetClientByActorAsync(TenantId tenantId, Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<ClientDto?>(null);

        public Task<IReadOnlyList<(TenantId TenantId, Guid ClientId, string TenantName)>> GetStudiosWhereActorIsClientAsync(Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<(TenantId, Guid, string)>>([]);
    }

    // The discipline selector reads the Practitioner taxonomy through the Web host; only
    // GetDisciplineTaxonomy is exercised by CreateSlotPage — the rest are unsupported stubs.
    private sealed class FakePractitionerClient : IPractitionerClient
    {

        // #5129 — the owner-editable public handle. Not exercised here; the body only calls SetSlugAsync
        // when the value actually changed, so an untouched slug never reaches this.
        public Task SetSlugAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<bool> IsSlugAvailableAsync(FlowOS.Modules.Practitioner.Domain.ValueObjects.PractitionerProfileId profileId, string slug, CancellationToken cancellationToken)
            => Task.FromResult(true);
        public IReadOnlyList<DisciplineTaxonomyEntry> GetDisciplineTaxonomy() =>
        [
            new DisciplineTaxonomyEntry("Ashtanga Mysore", "Fire"),
            new DisciplineTaxonomyEntry("Yin", "Water"),
        ];

        // #2825 — when set, the discipline select scopes to this profile's disciplines instead of the
        // full taxonomy. Null (default) → the page falls back to GetDisciplineTaxonomy().
        public PractitionerProfileDto? OwnProfile { get; set; }

        public Task<PractitionerProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(OwnProfile);
        public Task<PractitionerProfileDto> CreateProfileAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> ActivateProfileAsync(PractitionerProfileId profileId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDisciplinesAsync(PractitionerProfileId profileId, IReadOnlyList<(string Name, string Category)> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> AddDisciplineAsync(PractitionerProfileId profileId, string name, string category, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> RemoveDisciplineAsync(PractitionerProfileId profileId, string name, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PublicPractitionerProfileDto?> GetPublicProfileBySlugAsync(string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetPracticeSinceAsync(PlatformActorId actorId, int? year, CancellationToken ct) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetSocialLinksAsync(PlatformActorId actorId, IReadOnlyDictionary<SocialNetwork, string?> links, CancellationToken ct) => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetBioAsync(PlatformActorId id, string? bio, CancellationToken ct) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken) =>
            throw new NotSupportedException();
        public Task<PractitionerProfileDto> AddGalleryItemAsync(PlatformActorId actorId, string contentType, Stream stream, long size, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<PractitionerProfileDto> ReorderGalleryAsync(PlatformActorId actorId, IReadOnlyList<string> itemRefs, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<PractitionerProfileDto> RemoveGalleryItemAsync(PlatformActorId actorId, string itemRef, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    // #5010 — the default fake (FlowOSTestContext.NullPaymentProviderConnectionsClient) always reports the
    // trial policy Disabled, which is right for every OTHER test on this page but cannot exercise the note
    // itself. This one reports it Enabled and never connects a payment provider, so only the trial-no-price
    // note is in play — never the unrelated #2981 free-class prepay note.
    private sealed class FakeTrialPolicyPaymentsClient(bool trialEnabled) : IPaymentProviderConnectionsClient
    {
        public Task<bool> IsProAsync(PaymentsSubject subject, CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<IReadOnlyList<PaymentProviderConnectionDto>> GetConnectionsAsync(PaymentsSubject subject, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PaymentProviderConnectionDto>>([]);

        public Task<PaymentTimingPolicy> GetPaymentTimingPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult(PaymentTimingPolicy.Off);

        public Task<TrialClassPolicyResult> GetTrialClassPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult(trialEnabled
                ? new TrialClassPolicyResult(true, TrialPricingMode.Free, null)
                : TrialClassPolicyResult.Disabled);

        public Task<PaymentsAdminResult> ConnectAsync(PaymentsSubject subject, PaymentProvider provider, string credential, Guid connectedByUserId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PaymentsAdminResult> RotateAsync(PaymentsSubject subject, PaymentProvider provider, string newCredential, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        // #6427 — MonobankTerminal's own connect/rotate; none of these fakes exercise it.
        public Task<PaymentsAdminResult> ConnectMonobankTerminalAsync(PaymentsSubject subject, string merchantToken, Guid connectedByUserId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PaymentsAdminResult> RotateMonobankTerminalAsync(PaymentsSubject subject, string merchantToken, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PaymentsAdminResult> UpdatePayoutAsync(PaymentsSubject subject, PaymentProvider provider, string maskedAccountDisplay, string? recipientDisplayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PaymentsAdminResult> DisconnectAsync(PaymentsSubject subject, PaymentProvider provider, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PaymentsAdminResult> SetPaymentTimingPolicyAsync(Guid tenantId, PaymentTimingPolicy policy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PaymentsAdminResult> SetTrialClassPolicyAsync(Guid tenantId, bool enabled, TrialPricingMode mode, long? discountedPriceKopecks, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    // #5571 — reports "Connected" for exactly one subject (or none), so a test can prove the note asks the
    // subject `HostLeaseOwnership` would actually resolve to rather than always the studio. Policy Optional
    // throughout: `BookingPaymentFlowResolver.Describe` only reaches `NoProvider` past a `PolicyOff` check,
    // and this fixture exists to exercise that branch.
    // #5571 review (flowos-devops) — every read fails, so `LoadPaymentContextAsync`'s catch is what a test
    // about `_payContextFailed` actually needs: proof that a thrown read suppresses BOTH notes rather than
    // falling through with `_payProviderConnected`'s unset default standing in for a verified answer.
    private sealed class ThrowingPaymentsClient : IPaymentProviderConnectionsClient
    {
        public Task<bool> IsProAsync(PaymentsSubject subject, CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<PaymentTimingPolicy> GetPaymentTimingPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
            => throw new InvalidOperationException("payments.policy_unavailable");

        public Task<IReadOnlyList<PaymentProviderConnectionDto>> GetConnectionsAsync(PaymentsSubject subject, CancellationToken cancellationToken)
            => throw new InvalidOperationException("payments.connections_unavailable");

        public Task<TrialClassPolicyResult> GetTrialClassPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
            => throw new InvalidOperationException("payments.trial_policy_unavailable");

        public Task<PaymentsAdminResult> ConnectAsync(PaymentsSubject subject, PaymentProvider provider, string credential, Guid connectedByUserId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PaymentsAdminResult> RotateAsync(PaymentsSubject subject, PaymentProvider provider, string newCredential, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        // #6427 — MonobankTerminal's own connect/rotate; none of these fakes exercise it.
        public Task<PaymentsAdminResult> ConnectMonobankTerminalAsync(PaymentsSubject subject, string merchantToken, Guid connectedByUserId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PaymentsAdminResult> RotateMonobankTerminalAsync(PaymentsSubject subject, string merchantToken, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PaymentsAdminResult> UpdatePayoutAsync(PaymentsSubject subject, PaymentProvider provider, string maskedAccountDisplay, string? recipientDisplayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PaymentsAdminResult> DisconnectAsync(PaymentsSubject subject, PaymentProvider provider, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PaymentsAdminResult> SetPaymentTimingPolicyAsync(Guid tenantId, PaymentTimingPolicy policy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PaymentsAdminResult> SetTrialClassPolicyAsync(Guid tenantId, bool enabled, TrialPricingMode mode, long? discountedPriceKopecks, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class PerSubjectPaymentsClient(PaymentsSubject? connectedSubject, PaymentProvider provider = PaymentProvider.LiqPay)
        : IPaymentProviderConnectionsClient
    {
        public Task<bool> IsProAsync(PaymentsSubject subject, CancellationToken cancellationToken) => Task.FromResult(true);

        public Task<IReadOnlyList<PaymentProviderConnectionDto>> GetConnectionsAsync(PaymentsSubject subject, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PaymentProviderConnectionDto>>(subject == connectedSubject
                ? [new PaymentProviderConnectionDto(
                    Guid.NewGuid(), provider.ToString(), "Connected", 1,
                    null, null, Guid.NewGuid(), DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, null)]
                : []);

        public Task<PaymentTimingPolicy> GetPaymentTimingPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult(PaymentTimingPolicy.Optional);

        public Task<TrialClassPolicyResult> GetTrialClassPolicyAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult(TrialClassPolicyResult.Disabled);

        public Task<PaymentsAdminResult> ConnectAsync(PaymentsSubject subject, PaymentProvider provider, string credential, Guid connectedByUserId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PaymentsAdminResult> RotateAsync(PaymentsSubject subject, PaymentProvider provider, string newCredential, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        // #6427 — MonobankTerminal's own connect/rotate; none of these fakes exercise it.
        public Task<PaymentsAdminResult> ConnectMonobankTerminalAsync(PaymentsSubject subject, string merchantToken, Guid connectedByUserId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PaymentsAdminResult> RotateMonobankTerminalAsync(PaymentsSubject subject, string merchantToken, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PaymentsAdminResult> UpdatePayoutAsync(PaymentsSubject subject, PaymentProvider provider, string maskedAccountDisplay, string? recipientDisplayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PaymentsAdminResult> DisconnectAsync(PaymentsSubject subject, PaymentProvider provider, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PaymentsAdminResult> SetPaymentTimingPolicyAsync(Guid tenantId, PaymentTimingPolicy policy, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PaymentsAdminResult> SetTrialClassPolicyAsync(Guid tenantId, bool enabled, TrialPricingMode mode, long? discountedPriceKopecks, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    // #5571 — a single live, Active lease for exactly one (tenant, grantee) pair, covering `hallId` (null
    // = the whole studio, mirroring `LeasedHostGrant.HallId`'s own meaning). Every other actor authorises
    // nothing, proving the prediction does not default to "practitioner" just because SOME actor is asking.
    private sealed class FixedHostLeaseClient(Guid tenantId, Guid grantedToActorId, Guid? hallId, string? hallName = null, string? studioName = null) : FlowOS.Web.Leasing.IHostLeaseClient
    {
        public Task<IReadOnlyList<FlowOS.Web.Leasing.LeaseClassDto>> GetClassesAsync(FlowOS.Web.Leasing.HostLeaseDto lease, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<FlowOS.Web.Leasing.LeaseClassDto>>([]);


        public Task<IReadOnlyList<FlowOS.Web.Leasing.HostLeaseDto>> GetForStudioAsync(TenantId studioTenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<FlowOS.Web.Leasing.HostLeaseDto>> GetForGranteeAsync(PlatformActorId granteeActorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<FlowOS.Web.Leasing.HostLeaseDto>>(granteeActorId.Value == grantedToActorId
                ? [new FlowOS.Web.Leasing.HostLeaseDto(
                    Guid.NewGuid(), tenantId, studioName ?? string.Empty, grantedToActorId, string.Empty, hallId, hallName,
                    DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30), 0,
                    "Active", DateTimeOffset.UtcNow.AddDays(-2), DateTimeOffset.UtcNow.AddDays(-1), null, null)]
                : []);

        public Task<IReadOnlyList<FlowOS.Web.Leasing.LeaseCandidate>> GetLeaseCandidatesAsync(TenantId studioTenantId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Modules.Leasing.Domain.HostLeases.HostLeaseId> ProposeAsync(TenantId studioTenantId, PlatformActorId granteeActorId, Guid? proposedHallId, DateTimeOffset effectiveFromUtc, DateTimeOffset effectiveToUtc, long rateKopecks, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Web.Leasing.HostLeaseDto> AcceptAsync(TenantId studioTenantId, FlowOS.Modules.Leasing.Domain.HostLeases.HostLeaseId id, PlatformActorId granteeActorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Web.Leasing.HostLeaseDto> DeclineAsync(TenantId studioTenantId, FlowOS.Modules.Leasing.Domain.HostLeases.HostLeaseId id, PlatformActorId granteeActorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Web.Leasing.HostLeaseDto> WithdrawAsync(TenantId studioTenantId, FlowOS.Modules.Leasing.Domain.HostLeases.HostLeaseId id, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<FlowOS.Web.Leasing.HostLeaseDto> EndAsync(TenantId studioTenantId, FlowOS.Modules.Leasing.Domain.HostLeases.HostLeaseId id, string reasonCode, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
