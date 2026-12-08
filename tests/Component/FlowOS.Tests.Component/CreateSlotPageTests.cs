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

    // #5606 — the separate «Назва» field (and its [Required]) is retired: Title now auto-composes from
    // Дисципліна, so it is only ever empty when Дисципліна is ALSO unset. Before this rewrite the model's
    // own Required-on-Title would have silently blocked EditContext.Validate() before CreateAsync's own
    // clearer DisciplineRequired message could ever run — an untouched fresh page's Save would have done
    // nothing and said nothing. This proves the real, current failure path: Дисципліна's own message.
    [Fact]
    public void Should_Show_Validation_Errors_When_Nothing_Is_Selected_On_Submit()
    {
        var cut = RenderPage();

        cut.Find("form").Submit();   // save now lives in the contextual dock; the EditForm still submits on form submit (#2065)

        Assert.Contains("reaches no one", cut.Markup);
    }

    // #3351 — supersedes #2836's "no min" (owner ruling 2026-07-28): a past-started class is unbookable
    // everywhere in the domain, so creating one is meaningless and the domain now refuses a past start
    // on Create. The picker's `min` is the courtesy front line for that rule on a NEW slot.
    [Fact]
    public void StartField_HasMin_SoBackdatingANewSlotIsDiscouraged()
    {
        var cut = RenderPage();

        // #5844 follow-up (TS-001) — DateOnlyMode renders no native input at all any more (its own
        // native-date-locale bug fix), so the courtesy floor now lives on the calendar grid's OWN day
        // buttons: any day before today is `disabled`, not merely a native `min` attribute. The Дата
        // field's trigger is always rendered (dtf-trigger) but the popup itself only renders
        // once opened.
        cut.Find("button.dtf-trigger").Click();
        Assert.Contains(cut.FindAll("button.dtf-day"), d => d.HasAttribute("disabled"));
    }

    // #5844 — Початок is now UNCONDITIONALLY TimeOnlyMode (split from Дата, DateOnlyMode), not only under
    // calendar-prefill: FlowDateTimeField must render FlowTimeField's 24h select-pair there, never a
    // native input[type=time] (whose 12h/24h form follows the browser's UI locale) — regardless of
    // whether the page arrived via ?date=. The raw End picker no longer renders by default at all (it
    // surfaces only behind the manual-override toggle, #5844), so there is exactly ONE TimeOnlyMode
    // field on this page now, not two — superseding #3943's original "both slot-start/slot-end" claim.
    [Fact]
    public void StartTimeField_AlwaysRendersFlowTimeField_NoNativeTimeInput()
    {
        var cut = RenderPage();

        Assert.DoesNotContain("type=\"time\"", cut.Markup);
        Assert.Single(cut.FindAll(".ftf-trigger"));   // Початок's single time trigger only
        Assert.Empty(cut.FindAll(".ftf select"));
    }

    [Fact]
    public void Should_Preserve_Title_Value_When_Api_Returns_Error()
    {
        _scheduleClient.ThrowOnCreate = true;
        var cut = RenderPage();

        // #5606 — the pencil only renders once Title is non-empty (it is an affordance on an EXISTING
        // name, not a standing control), so Дисципліна must be picked first to compose a starting title
        // before SetTitle's own edit can override it.
        SelectDiscipline(cut);
        SetTitle(cut, "Morning Flow");
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();   // save now lives in the contextual dock; the EditForm still submits on form submit (#2065)

        Assert.Equal("Morning Flow", TitleValue(cut));
        Assert.Contains("unexpected error", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    // #8543. The prefilled session is built from the studio clock: on the spring-forward night (2027-03-28 in Kyiv, 03:00 -> 04:00) the next full hour of
    // 02:30 is a wall time that does not exist, and Start 03:00 / End 04:00 were the same instant, so the save was refused. The instants either side of
    // the jump, and the autumn change day as the control.
    [Theory]
    [InlineData("2027-03-27T23:30:00Z")]
    [InlineData("2027-03-28T00:00:30Z")]
    [InlineData("2027-03-28T00:30:00Z")]
    [InlineData("2027-03-28T00:59:00Z")]
    [InlineData("2027-03-28T01:05:00Z")]
    [InlineData("2027-10-31T00:30:00Z")]
    public void TheProposedSession_IsAnHourLongAndInTheFuture_AroundADaylightSavingChange(string now)
    {
        var pinned = DateTimeOffset.Parse(now);
        Services.AddSingleton(new FlowOS.Web.Scheduling.StudioTime(
            new Microsoft.Extensions.Configuration.ConfigurationBuilder().Build(), new FixedClock(pinned)));
        var cut = RenderPage();

        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.True(_scheduleClient.CreateCalled, "the proposed session was refused");
        Assert.Equal(TimeSpan.FromHours(1), _scheduleClient.LastCreateEndUtc - _scheduleClient.LastCreateStartUtc);
        Assert.True(_scheduleClient.LastCreateStartUtc > pinned);
    }

    // #8849 / D52-C8 — the flat form (the wizard is behind its flag) returns to the calendar, on the class's date and naming it, when the calendar sent the person here.
    [Fact]
    public void Should_Return_To_The_Calendar_On_The_Date_When_The_Entry_Came_From_There()
    {
        var cut = RenderPage();
        Services.GetRequiredService<NavigationManager>().NavigateTo("/admin/schedule/new?date=2026-10-31&returnUrl=%2Fcalendar");

        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        var landed = new Uri(Services.GetRequiredService<NavigationManager>().Uri);
        Assert.Equal("/calendar", landed.AbsolutePath);
        Assert.Contains("date=", landed.Query);
        Assert.Contains("created=", landed.Query);
    }

    [Fact]
    public void Should_Navigate_To_List_After_Successful_Create()
    {
        var cut = RenderPage();

        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();   // save now lives in the contextual dock; the EditForm still submits on form submit (#2065)

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.Contains("/admin/schedule", nav.Uri);
    }

    // #3659 (owner ruling, variant 3, 2026-08-07) — pressing the dock's normal Save now opens the class
    // for booking immediately, unconditionally. A hint saying otherwise (the rejected first version of
    // this fix) would have needed a conditional default to stay true — the same "I filled it in and
    // it's still a draft" defect in a new shape.
    [Fact]
    public async Task Should_OpenForBooking_ByDefault_OnNormalCreate()
    {
        var cut = RenderPage();

        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        await Task.Delay(1);
        Assert.True(_scheduleClient.CreateCalled);
        Assert.Equal(true, _scheduleClient.LastOpenForBooking);
    }

    // The explicit escape hatch: a host who deliberately wants a draft has one unmistakable action,
    // separate from the primary Save — never an accidental outcome of it.
    // #5606 — the draft action moved from an inline button into the dock as a third, secondary key
    // (DockKeyKind.Default) between Cancel and the confirm key.
    [Fact]
    public async Task Should_SaveAsDraft_WhenTheExplicitDraftActionIsUsed()
    {
        var cut = RenderPage();
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));

        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        // #5606 — Cancel is ALSO DockKeyKind.Default (its own default), so the draft key is picked out
        // by its icon ("draft") rather than by kind alone.
        var draft = dock.Current!.Keys!.Single(k => k.IconName == "draft");
        await cut.InvokeAsync(() => draft.OnClick.InvokeAsync());

        await Task.Delay(1);
        Assert.True(_scheduleClient.CreateCalled);
        Assert.Equal(false, _scheduleClient.LastOpenForBooking);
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

    [Fact]
    public void Should_Pass_Selected_Discipline_Slug_To_CreateSlot()
    {
        var cut = RenderPage();

        SelectDiscipline(cut, "Ashtanga Mysore");
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.Equal("Ashtanga Mysore", _scheduleClient.LastDiscipline);
    }

    // #2507 — a discipline is now required to create a class; a slot with no discipline can no longer
    // be created. Submitting without one must perform no create call at all and surface the validation
    // message, rather than (as before) creating a slot with a null discipline.
    [Fact]
    public void Should_Not_Create_When_No_Discipline_Selected()
    {
        var cut = RenderPage();

        cut.Find("form").Submit();

        Assert.False(_scheduleClient.CreateCalled);
        // #4090 — "Choose a discipline" alone is a false-positive substring: it's a PREFIX of
        // CreateSlot.DisciplinePlaceholder ("Choose a discipline"), which FlowSelect always renders on its
        // trigger while nothing is selected — present from the very first render, whether or not the
        // validation message ever painted. Assert on text unique to CreateSlot.DisciplineRequired instead.
        Assert.Contains("reaches no one", cut.Markup);
    }

    // #3650 — CanSave used to disable the dock's Save key outright until Дисципліна/Простір/Викладач
    // were all chosen, so pressing it did nothing and said nothing: the message this test checks for
    // (DisciplineRequired, already wired into CreateAsync since #2507) could never be reached from the
    // key that is the page's actual save affordance. The key must now always be pressable — the missing
    // field is reported by attempting the save, exactly like Назва/Час/Місткість already behave on this
    // same form — never by a silently inert button.
    [Fact]
    public async Task DockSaveKey_IsNeverDisabled_AndReportsWhatIsMissing_WhenRequiredSelectsAreEmpty()
    {
        var cut = RenderPage();
        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));

        // Discipline/Space/Instructor left unset on purpose.

        var save = dock.Current!.Keys!.First(k => k.Kind == DockKeyKind.Primary);
        Assert.True(save.Enabled, "the Save key must stay pressable so a missing field can be reported, not hidden behind a disabled control");

        await cut.InvokeAsync(() => save.OnClick.InvokeAsync());

        Assert.False(_scheduleClient.CreateCalled);
        // #4090 — "Choose a discipline" alone is a false-positive substring: it's a PREFIX of
        // CreateSlot.DisciplinePlaceholder ("Choose a discipline"), which FlowSelect always renders on its
        // trigger while nothing is selected — present from the very first render, whether or not the
        // validation message ever painted. Assert on text unique to CreateSlot.DisciplineRequired instead.
        Assert.Contains("reaches no one", cut.Markup);
    }

    // #4090 — the test above calls `save.OnClick.InvokeAsync()` as a bare delegate, which bUnit happens to re-render
    // `cut` for regardless; it does NOT reproduce the actual click path, which lands inside FlowDock's OWN
    // @onclick (FlowDock.razor's HandleKey), a component outside this page's render tree. Blazor's
    // automatic post-event StateHasChanged fires on the RECEIVER of the event — FlowDock — not on
    // CreateSlotPage, so setting `_message` from a dock-invoked save never painted: reproduced live
    // (clean repro, clicks delivered, zero DOM feedback) while Назва's error — EditContext/ValidationMessage-
    // driven, which self-renders independently — worked. This test renders FlowDock for real and clicks its
    // actual button, so it fails without CreateSlotPage.SaveFromDock's explicit StateHasChanged().
    [Fact]
    public void DockSaveKey_ClickedThroughRealFlowDock_ReportsWhatIsMissing()
    {
        var cut = RenderPage();
        var dockCut = Render<FlowDock>();
        dockCut.WaitForAssertion(() => Assert.NotEmpty(dockCut.FindAll("button.ar-key--main")));

        // Discipline/Space/Instructor left unset on purpose.

        dockCut.Find("button.ar-key--main").Click();

        Assert.False(_scheduleClient.CreateCalled);
        // #4090 — "Choose a discipline" alone is a false-positive substring: it's a PREFIX of
        // CreateSlot.DisciplinePlaceholder ("Choose a discipline"), which FlowSelect always renders on its
        // trigger while nothing is selected — present from the very first render, whether or not the
        // validation message ever painted. Assert on text unique to CreateSlot.DisciplineRequired instead.
        Assert.Contains("reaches no one", cut.Markup);
    }

    // #4796 — a Teacher with no studio (no tenant claim) used to meet a dead end here: a raw context
    // sentence, no next step, and the dock's Save key still pressable over an empty form (which reached
    // a downstream tenant-scoped call and surfaced as an unexplained 403). The Forbidden panel must now
    // offer a real path, and the Save key must be unreachable — there is nothing this page could submit.
    [Fact]
    public void TeacherWithNoTenant_SeesForbiddenPanelWithCollaborationsCta_AndSaveKeyDisabled()
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/admin/schedule/new");
        ViewAs(AppFacet.Teacher);

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Teacher with no studio"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Teacher),
            // No tenant_id claim at all — the exact reported scenario.
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateSlotPage>());

        // #5606 — the retired «Назва» field is no longer a valid absence signal (the panel header always
        // renders, whatever the body state). Дисципліна only renders in the Ready-state form body.
        Assert.DoesNotContain(cut.FindAll(".op-label"), l => l.TextContent.Contains("Discipline"));

        var cta = cut.Find("a.flow-btn-link");
        Assert.Equal("/practitioner/collaborations", cta.GetAttribute("href"));

        var dock = Services.GetRequiredService<ShellDockState>();
        cut.WaitForAssertion(() => Assert.NotNull(dock.Current?.Keys));
        var save = dock.Current!.Keys!.First(k => k.Kind == DockKeyKind.Primary);
        Assert.False(save.Enabled, "there is nothing to submit with no studio context — the Save key must not invite a call the domain will refuse");
    }

    // #5871 (supersedes #2825) — the discipline select scopes to the SELECTED INSTRUCTOR's own profile
    // disciplines, not the whole platform taxonomy: an instructor teaches a handful of practices, and
    // burying them under every platform discipline is both misleading and unusable. Once an instructor
    // with a profile is chosen, the list shows theirs; the taxonomy-only entries are absent.
    [Fact]
    public void Discipline_Dropdown_Shows_Selected_Instructors_Own_Disciplines_Not_Full_Taxonomy()
    {
        _instructorClient.DefaultInstructorLinkedActorId = Guid.NewGuid();
        _practitionerClient.OwnProfile = new PractitionerProfileDto(
            Guid.NewGuid(), Guid.NewGuid(), "Олена", "olena", "Active",
            [new DisciplineDto("Hatha", "Yoga", "Earth"), new DisciplineDto("Vinyasa", "Yoga", "Wood")],
            [], null, null, DateTimeOffset.UtcNow);

        var cut = RenderPage();
        SelectInstructor(cut);

        Assert.Contains("Hatha", cut.Markup);
        Assert.Contains("Vinyasa", cut.Markup);
        Assert.DoesNotContain("Ashtanga Mysore", cut.Markup);   // taxonomy-only → hidden once the instructor has their own
    }

    // #5871 — an instructor linked to an account with no disciplines configured yet still needs a
    // fillable required field: the list falls back to the full taxonomy rather than rendering empty.
    [Fact]
    public void Discipline_Dropdown_Falls_Back_To_Taxonomy_When_Instructor_Has_No_Disciplines()
    {
        _instructorClient.DefaultInstructorLinkedActorId = Guid.NewGuid();
        _practitionerClient.OwnProfile = new PractitionerProfileDto(
            Guid.NewGuid(), Guid.NewGuid(), "New", "new-instructor", "Active",
            [], [], null, null, DateTimeOffset.UtcNow);

        var cut = RenderPage();
        SelectInstructor(cut);

        Assert.Contains("Ashtanga Mysore", cut.Markup);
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

    // #5871 — picking a discipline before an instructor is known (full taxonomy), then choosing an
    // instructor whose own list doesn't offer it, must drop the now-invalid selection rather than
    // silently keeping a value the reloaded OptionPicker no longer lists.
    [Fact]
    public void Changing_Instructor_Drops_A_Discipline_The_New_Instructor_Does_Not_Teach()
    {
        _instructorClient.DefaultInstructorLinkedActorId = Guid.NewGuid();
        _practitionerClient.OwnProfile = new PractitionerProfileDto(
            Guid.NewGuid(), Guid.NewGuid(), "Олена", "olena", "Active",
            [new DisciplineDto("Hatha", "Yoga", "Earth")], [], null, null, DateTimeOffset.UtcNow);

        var cut = RenderPage();
        SelectDiscipline(cut, "Ashtanga Mysore");   // full taxonomy, no instructor chosen yet
        SelectInstructor(cut);                      // Олена only teaches Hatha

        cut.Find("form").Submit();

        Assert.False(_scheduleClient.CreateCalled, "the dropped discipline must be reported as missing, not silently saved");
        Assert.Contains("reaches no one", cut.Markup);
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

    // #5357 — this is the test that would have caught the reported bug: every other create test only
    // asserted CreateCalled, never that the current actor's id actually reached the client call. The page
    // had a working GetActorIdAsync() (used elsewhere on this same page, #2825) and never passed its
    // result into CreateSlotAsync/CreateSlotSeriesAsync — a gap invisible to any assertion that stops at
    // "the call happened".
    [Fact]
    public void Should_Pass_Current_Actor_To_CreateSlot()
    {
        var actorId = Guid.NewGuid();
        var cut = RenderPageWithActor(actorId);

        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.True(_scheduleClient.CreateCalled);
        Assert.Equal(new PlatformActorId(actorId), _scheduleClient.LastCreatedByActorId);
    }

    [Fact]
    public void Should_Pass_Current_Actor_To_CreateSlotSeries()
    {
        var actorId = Guid.NewGuid();
        var cut = RenderPageWithActor(actorId, type: "series");

        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.True(_scheduleClient.SeriesCreated);
        Assert.Equal(new PlatformActorId(actorId), _scheduleClient.LastSeriesCreatedByActorId);
    }

    [Fact]
    public void Should_Pass_Description_To_CreateSlot()
    {
        var cut = RenderPage();

        ExpandAccordion(cut, "Appearance"); // #5844 — Опис/Обкладинка now live inside the Оформлення accordion
        cut.Find("textarea[name=slot-description]").Change("A gentle morning practice.");
        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.Equal("A gentle morning practice.", _scheduleClient.LastDescription);
    }

    // #4766 — cropping a cover image (FlowUpload's OnCropped, CropShape.Wide — not the raw InputFile
    // this test used before the migration off it) uploads it via ScheduleClient.UploadSlotCoverImageAsync
    // on save (same upload-then-store-URL shape as the Hall/Venues photo control) and carries the
    // resulting URL into CreateSlotAsync.
    [Fact]
    public async Task Should_Upload_And_Pass_CoverImageUrl_When_Cropped()
    {
        var cut = RenderPage();

        ExpandAccordion(cut, "Appearance"); // #5844 — FlowUpload now lives inside the Оформлення accordion
        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        var upload = cut.FindComponent<FlowUpload>();
        await cut.InvokeAsync(() => upload.Instance.OnCropped.InvokeAsync(new CroppedImage([1, 2, 3], "image/jpeg", "cover.jpg")));
        cut.Find("form").Submit();

        Assert.True(_scheduleClient.UploadCalled);
        Assert.Equal(_scheduleClient.UploadedCoverImageUrl, _scheduleClient.LastCoverImageUrl);
    }

    [Fact]
    public void Should_Pass_Null_CoverImageUrl_When_No_File_Picked()
    {
        var cut = RenderPage();

        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.False(_scheduleClient.UploadCalled);
        Assert.Null(_scheduleClient.LastCoverImageUrl);
    }

    [Fact]
    public void Should_Pass_Null_Description_When_Blank()
    {
        var cut = RenderPage();

        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.Null(_scheduleClient.LastDescription);
    }

    [Fact]
    public void Should_Convert_Price_Uah_To_Kopecks_On_CreateSlot()
    {
        var cut = RenderPage();

        cut.Find("input[name=slot-price]").Change("250.50");
        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.Equal(25050, _scheduleClient.LastPriceKopecks);
    }

    [Fact]
    public void Should_Pass_Null_Price_When_Empty()
    {
        var cut = RenderPage();

        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.Null(_scheduleClient.LastPriceKopecks);
    }

    // #5010 — TrialEligibilityLookup.ResolveAsync never applies a trial discount to an unpriced slot, so
    // an enabled trial policy against a free class silently applies to nothing. The note tells the host
    // why, mirroring #2981's free-class prepay note in the same `.cs-mismatch` idiom.
    [Fact]
    public void ShowsTrialNoPriceNote_When_TrialPolicyEnabled_AndClassLeftFree()
    {
        Services.AddSingleton<IPaymentProviderConnectionsClient>(
            new FakeTrialPolicyPaymentsClient(trialEnabled: true));

        var cut = RenderPage();

        // #5844 — the merged warning is blur-gated (shown only once Ціна has been touched); touch it
        // with the value it already holds (empty) to commit without changing IsPriced.
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=slot-price]")));
        cut.Find("input[name=slot-price]").Change(string.Empty);

        cut.WaitForAssertion(() => Assert.Contains("trial policy is enabled", cut.Markup));
    }

    [Fact]
    public void Hides_TrialNoPriceNote_Once_APriceIsTyped()
    {
        Services.AddSingleton<IPaymentProviderConnectionsClient>(
            new FakeTrialPolicyPaymentsClient(trialEnabled: true));

        var cut = RenderPage();

        // Prove the load actually landed and the note was showing, so its disappearance below is caused
        // by typing a price — not by the async read never having completed. #5844 — touching the field
        // (still empty) is what reveals the blur-gated note in the first place.
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=slot-price]")));
        cut.Find("input[name=slot-price]").Change(string.Empty);
        cut.WaitForAssertion(() => Assert.Contains("trial policy is enabled", cut.Markup));

        cut.Find("input[name=slot-price]").Change("250");

        cut.WaitForAssertion(() => Assert.DoesNotContain("trial policy is enabled", cut.Markup));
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

    // #5571 — the reported bug's own shape: a studio HAS a rail (Pro, Connected, policy Optional), but the
    // acting practitioner holds a live lease (DEC-094 rule 2, #4626) over the whole studio and has no rail
    // of their own. Before this fix the note asked `PaymentsSubject.Studio` unconditionally and so saw a
    // connected provider and said nothing — this proves it now asks the PRACTITIONER instead.
    [Fact]
    public void ShowsNoProviderPrepayNote_When_ActingPractitionerHasLiveLease_ButNoRailOfTheirOwn()
    {
        var actorId = Guid.NewGuid();
        Services.AddSingleton<IPaymentProviderConnectionsClient>(
            new PerSubjectPaymentsClient(connectedSubject: PaymentsSubject.Studio(_tenantId)));
        Services.AddSingleton<FlowOS.Web.Leasing.IHostLeaseClient>(new FixedHostLeaseClient(_tenantId, actorId, hallId: null));

        var cut = RenderPageWithActor(actorId);
        cut.Find("input[name=slot-price]").Change("500");

        cut.WaitForAssertion(() => Assert.Contains("no payment provider connected", cut.Markup));
    }

    // The mirror case: the same live lease exists, but this time the PRACTITIONER is the one with the
    // rail and the studio has none — proving the note asks whichever subject `HostLeaseOwnership` would
    // actually resolve to, not "whichever one happens to be connected".
    [Fact]
    public void HidesNoProviderPrepayNote_When_TheLeasingPractitionerHasTheirOwnRail()
    {
        var actorId = Guid.NewGuid();
        Services.AddSingleton<IPaymentProviderConnectionsClient>(
            new PerSubjectPaymentsClient(connectedSubject: PaymentsSubject.Practitioner(actorId)));
        Services.AddSingleton<FlowOS.Web.Leasing.IHostLeaseClient>(new FixedHostLeaseClient(_tenantId, actorId, hallId: null));

        var cut = RenderPageWithActor(actorId);
        cut.Find("input[name=slot-price]").Change("500");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=slot-price]")));
        Assert.DoesNotContain("no payment provider connected", cut.Markup);
    }

    // No live lease at all (the ordinary studio host, or a practitioner whose lease has lapsed) must keep
    // asking the STUDIO, exactly as before #5571 — `FixedHostLeaseClient` with no grantee ever authorises
    // proves the prediction falls through rather than defaulting to "practitioner" on any actor id.
    [Fact]
    public void ShowsNoProviderPrepayNote_ForTheStudioItself_WhenNoLeaseExists()
    {
        var actorId = Guid.NewGuid();
        Services.AddSingleton<IPaymentProviderConnectionsClient>(
            new PerSubjectPaymentsClient(connectedSubject: null));

        var cut = RenderPageWithActor(actorId);
        cut.Find("input[name=slot-price]").Change("500");

        cut.WaitForAssertion(() => Assert.Contains("no payment provider connected", cut.Markup));
    }

    // #5571 — the lease's own scope can make the fresh prediction disagree with the FIRST hall's answer:
    // this lease authorises only `HathaOnlySpaceId`, not the auto-selected `DefaultSpaceId` a create form
    // always starts on (#2825). Before this fix the payment context loaded once, after first render, and
    // never again — switching halls left the note frozen on whatever the initial hall predicted, even
    // though a live lease is scoped to exactly the field the host just changed.
    [Fact]
    public void NoProviderPrepayNote_ReDerivesWhenTheSelectedHallChanges()
    {
        var actorId = Guid.NewGuid();
        // The STUDIO has a rail; the leasing practitioner does not — so the note must be ABSENT while
        // DefaultSpaceId (outside the lease) is selected, and APPEAR only once HathaOnlySpaceId is.
        Services.AddSingleton<IPaymentProviderConnectionsClient>(
            new PerSubjectPaymentsClient(connectedSubject: PaymentsSubject.Studio(_tenantId)));
        Services.AddSingleton<FlowOS.Web.Leasing.IHostLeaseClient>(
            new FixedHostLeaseClient(_tenantId, actorId, hallId: FakeScheduleAdminClient.HathaOnlySpaceId));

        var cut = RenderPageWithActor(actorId);
        cut.Find("input[name=slot-price]").Change("500");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=slot-price]")));
        Assert.DoesNotContain("no payment provider connected", cut.Markup);

        SelectSpace(cut, FakeScheduleAdminClient.HathaOnlySpaceId);

        cut.WaitForAssertion(() => Assert.Contains("no payment provider connected", cut.Markup));
    }

    // #5571 review (flowos-devops) — before this fix, this note checked `PaymentProvider.LiqPay`
    // specifically, on the false claim of mirroring `BookingPage.razor` (stale since #5014). A studio
    // connected ONLY to Monobank would have failed this exact scenario: a real, working rail read as
    // "no payment provider connected" — precisely the false-cause failure mode this note's own PR body
    // names as worse than no note at all.
    [Fact]
    public void HidesNoProviderPrepayNote_WhenTheConnectedRailIsMonobankRatherThanLiqPay()
    {
        Services.AddSingleton<IPaymentProviderConnectionsClient>(
            new PerSubjectPaymentsClient(connectedSubject: PaymentsSubject.Studio(_tenantId), provider: PaymentProvider.Monobank));

        var cut = RenderPage();
        cut.Find("input[name=slot-price]").Change("500");

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=slot-price]")));
        Assert.DoesNotContain("no payment provider connected", cut.Markup);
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

    [Fact]
    public void Should_Book_Added_Participant_Into_The_New_Slot_On_Save()
    {
        var clientId = Guid.NewGuid();
        _crmClient.ClientsByTenant[_tenantId] = [SeedClient(clientId, "Marta", "Doroshenko")];

        var cut = RenderPage();
        AddParticipantViaPicker(cut, "Marta");
        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        var booking = Assert.Single(_bookingClient.Bookings);
        Assert.Equal(clientId, booking.ClientId);
        Assert.Equal(_scheduleClient.LastSlotId, booking.SlotId);
    }

    // ── #6766 — «Індивідуальне»: one seat, at most one named participant, a prefill from the URL.

    [Fact]
    public void Individual_Type_Fixes_Capacity_At_One_And_Locks_The_Stepper()
    {
        var cut = RenderPage(type: "individual");
        SelectSpace(cut);   // capacity 20

        Assert.Equal("1", CapacityValue(cut));
        Assert.All(cut.FindAll("button.flow-stepper__key"), b => Assert.True(b.HasAttribute("disabled")));
    }

    [Fact]
    public void Individual_Type_Is_Offered_In_The_Type_Picker()
    {
        var cut = RenderPage();

        Assert.Contains(cut.FindAll(".op-field .opt-chip"), c => c.TextContent.Contains("Individual"));
    }

    [Fact]
    public void Individual_Type_Takes_One_Participant_And_Then_Hides_The_Add_Row()
    {
        _crmClient.ClientsByTenant[_tenantId] = [SeedClient(Guid.NewGuid(), "Marta", "Doroshenko")];
        var cut = RenderPage(type: "individual");

        AddParticipantViaPicker(cut, "Marta");

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("button.fp-add")));
        Assert.Single(cut.FindAll(".fp-row"));
    }

    [Fact]
    public void Individual_With_A_Named_Participant_Saves_By_Invitation_And_Books_Them()
    {
        var clientId = Guid.NewGuid();
        _crmClient.ClientsByTenant[_tenantId] = [SeedClient(clientId, "Marta", "Doroshenko")];

        var cut = RenderPage(type: "individual");
        AddParticipantViaPicker(cut, "Marta");
        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.Equal(ScheduleEventType.Individual, _scheduleClient.LastCreateEventType);
        Assert.Equal(1, _scheduleClient.LastCapacity);
        Assert.True(_scheduleClient.LastByInvitation);
        var booking = Assert.Single(_bookingClient.Bookings);
        Assert.Equal(clientId, booking.ClientId);
    }

    [Fact]
    public void Individual_Without_A_Participant_Saves_An_Open_One_Seat_Session()
    {
        var cut = RenderPage(type: "individual");
        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.Equal(ScheduleEventType.Individual, _scheduleClient.LastCreateEventType);
        Assert.Equal(1, _scheduleClient.LastCapacity);
        Assert.False(_scheduleClient.LastByInvitation);
        Assert.Empty(_bookingClient.Bookings);
    }

    [Fact]
    public void A_Group_Class_With_A_Participant_Is_Never_By_Invitation()
    {
        _crmClient.ClientsByTenant[_tenantId] = [SeedClient(Guid.NewGuid(), "Marta", "Doroshenko")];

        var cut = RenderPage();
        AddParticipantViaPicker(cut, "Marta");
        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.False(_scheduleClient.LastByInvitation);
    }

    [Fact]
    public void Student_Prefill_Names_The_Participant_Shows_The_Badge_And_Moves_The_Time()
    {
        var clientId = Guid.NewGuid();
        _crmClient.ClientsByTenant[_tenantId] = [SeedClient(clientId, "Marta", "Doroshenko")];
        var day = DateOnly.FromDateTime(DateTime.UtcNow.AddDays(9));
        Services.GetRequiredService<NavigationManager>()
            .NavigateTo($"/admin/schedule/new?type=individual&student={clientId}&date={day:yyyy-MM-dd}&time=18:30");

        var cut = RenderPage();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Marta Doroshenko", cut.Find(".fp-name").TextContent);
            Assert.Contains("Marta Doroshenko", cut.Find(".ctxbadge").TextContent);
        });
        // Start 18:30 and the form's default one-hour length: End reads 19:30.
        Assert.Contains("until 19:30", cut.Markup);
    }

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

    [Fact]
    public void Priced_Class_Marks_Every_Participant_Not_Paid_Until_The_Host_Says_Otherwise()
    {
        _crmClient.ClientsByTenant[_tenantId] = [SeedClient(Guid.NewGuid(), "Marta", "Doroshenko")];

        var cut = RenderPage();
        cut.Find("input[name=slot-price]").Change("250");
        AddParticipantViaPicker(cut, "Marta");

        var marker = cut.Find(".fp-mk");
        Assert.Contains("fp-mk-owed", marker.ClassName);
        Assert.Contains("not paid", marker.TextContent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Unpriced_Class_Shows_No_Settlement_Marker_At_All()
    {
        _crmClient.ClientsByTenant[_tenantId] = [SeedClient(Guid.NewGuid(), "Marta", "Doroshenko")];

        var cut = RenderPage();
        AddParticipantViaPicker(cut, "Marta");

        // No price → no order → nothing to settle. «Безкоштовно» must not appear as the state of a row
        // that was never chargeable: it would claim a waiver where no charge ever existed.
        Assert.Empty(cut.FindAll(".fp-mk"));
    }

    [Fact]
    public void Comped_Participant_Is_Settled_Against_That_Bookings_Own_Order()
    {
        var clientId = Guid.NewGuid();
        _crmClient.ClientsByTenant[_tenantId] = [SeedClient(clientId, "Marta", "Doroshenko")];

        var cut = RenderPage();
        cut.Find("input[name=slot-price]").Change("250");
        AddParticipantViaPicker(cut, "Marta");
        PickSettlement(cut, "free");
        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        var comp = Assert.Single(_paymentClient.Comps);
        // The order id is the one the student's own pay key reads (BookingPaymentOrderId.For), taken from
        // the booking this save actually created — not a shape this test asserts against itself.
        Assert.Equal($"booking-{_bookingClient.BookingIdsByClient[clientId]}", comp.OrderId);
        Assert.Equal(25000, comp.AmountKopecks);
        Assert.Empty(_paymentClient.Offline);
    }

    [Fact]
    public void PaidAtDesk_Participant_Is_Recorded_As_Money_Received()
    {
        var clientId = Guid.NewGuid();
        _crmClient.ClientsByTenant[_tenantId] = [SeedClient(clientId, "Marta", "Doroshenko")];

        var cut = RenderPage();
        cut.Find("input[name=slot-price]").Change("250");
        AddParticipantViaPicker(cut, "Marta");
        PickSettlement(cut, "paid at the studio");
        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        var offline = Assert.Single(_paymentClient.Offline);
        Assert.Equal($"booking-{_bookingClient.BookingIdsByClient[clientId]}", offline.OrderId);
        Assert.Equal(25000, offline.AmountKopecks);
        Assert.Empty(_paymentClient.Comps);
    }

    // The control the two above need: the DEFAULT must write nothing, or «settled» and «not settled»
    // would once again be the same state — the whole defect. The booking still happens, so this is a
    // should-succeed case, not merely an absence.
    [Fact]
    public void Unsettled_Participant_Is_Booked_And_No_Settlement_Row_Is_Written()
    {
        var clientId = Guid.NewGuid();
        _crmClient.ClientsByTenant[_tenantId] = [SeedClient(clientId, "Marta", "Doroshenko")];

        var cut = RenderPage();
        cut.Find("input[name=slot-price]").Change("250");
        AddParticipantViaPicker(cut, "Marta");
        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.Single(_bookingClient.Bookings);
        Assert.Empty(_paymentClient.Comps);
        Assert.Empty(_paymentClient.Offline);
    }

    [Fact]
    public void A_Settlement_That_Fails_Names_The_Participant_Instead_Of_Navigating_Away()
    {
        var clientId = Guid.NewGuid();
        _crmClient.ClientsByTenant[_tenantId] = [SeedClient(clientId, "Marta", "Doroshenko")];
        _paymentClient.ThrowOnRecord = new InvalidOperationException("payment.order_already_recorded");

        var cut = RenderPage();
        cut.Find("input[name=slot-price]").Change("250");
        AddParticipantViaPicker(cut, "Marta");
        PickSettlement(cut, "free");
        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        // The seat is kept — reverting it would punish the student for a payments-side failure — and the
        // host is told WHOSE settlement did not land, since only they can reconcile it.
        Assert.Single(_bookingClient.Bookings);
        Assert.Contains("Marta", cut.Markup);
        Assert.Contains("could not be recorded", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    private static void PickSettlement(
        IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string optionText)
    {
        cut.Find(".fp-mk").Click();
        cut.FindAll(".fp-settle-opt")
            .First(o => o.TextContent.Contains(optionText, StringComparison.OrdinalIgnoreCase))
            .Click();
    }

    // #5606 — Capacity is now derived from the hall (default 20 in the fake), so forcing the
    // over-capacity guard needs the narrow override, and — since validation now checks
    // Дисципліна/Простір/Викладач BEFORE Capacity (capacity has nothing to derive from without a
    // confirmed hall) — this scenario now needs all three selected to actually reach the capacity
    // check at all, unlike before this reordering.
    [Fact]
    public void Should_Block_Save_When_Participants_Exceed_Capacity()
    {
        _crmClient.ClientsByTenant[_tenantId] =
        [
            SeedClient(Guid.NewGuid(), "Marta", "Doroshenko"),
            SeedClient(Guid.NewGuid(), "Ivan", "Koval"),
        ];

        var cut = RenderPage();
        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        SetCapacityOverride(cut, "1");
        AddParticipantViaPicker(cut, "Marta");
        AddParticipantViaPicker(cut, "Ivan");
        cut.Find("form").Submit();

        Assert.False(_scheduleClient.CreateCalled);
        Assert.Empty(_bookingClient.Bookings);
        Assert.Contains("Too many participants", cut.Markup);
    }

    [Fact]
    public void Should_Keep_Slot_And_Report_When_A_Booking_Fails()
    {
        var clientId = Guid.NewGuid();
        _crmClient.ClientsByTenant[_tenantId] = [SeedClient(clientId, "Marta", "Doroshenko")];
        _bookingClient.FailFor.Add(clientId);

        var cut = RenderPage();
        AddParticipantViaPicker(cut, "Marta");
        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.True(_scheduleClient.CreateCalled);
        Assert.Empty(_bookingClient.Bookings);
        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.DoesNotContain("/admin/schedule", nav.Uri);
        Assert.Contains("0 of 1 booked", cut.Markup);
    }

    // ── Form variants (#2171) ────────────────────────────────────────────

    [Fact]
    public void Series_Type_Calls_Series_Path_With_Weekly_And_Default_Count()
    {
        var cut = RenderPage("series");

        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.True(_scheduleClient.SeriesCreated);
        Assert.False(_scheduleClient.CreateCalled);
        Assert.Equal(RecurrenceFrequency.Weekly, _scheduleClient.LastSeriesFrequency);
        Assert.Equal(8, _scheduleClient.LastSeriesCount);
        Assert.Null(_scheduleClient.LastSeriesUntil);
    }

    [Fact]
    public void Series_Type_Navigates_To_Schedule_After_Create()
    {
        var cut = RenderPage("series");

        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith("/admin/schedule", nav.Uri);
    }

    [Fact]
    public void Series_Type_Renders_Recurrence_Section_And_Hides_Participants()
    {
        var cut = RenderPage("series");

        Assert.NotEmpty(cut.FindAll("input[name=series-count]"));
        Assert.Empty(cut.FindAll("button.fp-add"));
    }

    [Fact]
    public void Masterclass_Type_Uses_Single_Create_Path()
    {
        var cut = RenderPage("masterclass");

        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.True(_scheduleClient.CreateCalled);
        Assert.False(_scheduleClient.SeriesCreated);
        Assert.Empty(cut.FindAll("input[name=series-count]"));
    }

    [Fact]
    public void Class_Type_Default_Uses_Single_Create_Path()
    {
        var cut = RenderPage("class");

        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.True(_scheduleClient.CreateCalled);
        Assert.False(_scheduleClient.SeriesCreated);
    }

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

    // The default hall (DefaultSpaceId) is seeded with capacity 20 (FakeScheduleAdminClient.GetHallsAsync).
    // No override interaction at all — the number shown is exactly the hall's own capacity.
    [Fact]
    public void Capacity_DefaultsToTheSelectedHallsCapacity_WithNoOverride()
    {
        var cut = RenderPage();

        SelectSpace(cut);   // DefaultSpaceId, capacity 20

        Assert.Equal("20", CapacityValue(cut));
    }

    // Switching hall re-derives the shown capacity from the NEW hall — proving it is read live, not
    // frozen from whichever hall was selected first (every seeded hall in the fake is capacity 20, so
    // this only proves re-derivation happens, not a numeric change — the two capacity-specific tests
    // below prove the actual number transmitted on save).
    [Fact]
    public void Capacity_ReDerivesWhenTheSelectedHallChanges()
    {
        var cut = RenderPage();

        SelectSpace(cut, FakeScheduleAdminClient.HathaOnlySpaceId);

        Assert.Equal("20", CapacityValue(cut));
    }

    // The narrow override: a host may cap a class BELOW its hall's capacity (owner ruling) — the typed
    // value, not the hall's own number, reaches CreateSlotAsync.
    [Fact]
    public void Capacity_Override_IsPassedToCreateSlot_WhenBelowTheHallsCapacity()
    {
        var cut = RenderPage();

        SelectDiscipline(cut);
        SelectSpace(cut);   // capacity 20
        SelectInstructor(cut);
        SetCapacityOverride(cut, "5");
        cut.Find("form").Submit();

        Assert.True(_scheduleClient.CreateCalled);
        Assert.Equal(5, _scheduleClient.LastCapacity);
    }

    // The override never raises capacity past the hall's own number (owner ruling: a slot may hold
    // FEWER people than its hall, never more). The input's own `max=` is a courtesy only — the actual
    // clamp is EffectiveCapacity's `Math.Min`, so this proves the CLAMPED number is what reaches
    // CreateSlotAsync, not the raw typed "999" (the override input still shows "999" while editing —
    // the display-time clamp only applies once the field reverts to its read-only state).
    [Fact]
    public void Capacity_Override_IsClampedToTheHallsCapacity_WhenTypedAbove()
    {
        var cut = RenderPage();

        SelectDiscipline(cut);
        SelectSpace(cut);   // capacity 20
        SelectInstructor(cut);
        SetCapacityOverride(cut, "999");
        cut.Find("form").Submit();

        Assert.True(_scheduleClient.CreateCalled);
        Assert.Equal(20, _scheduleClient.LastCapacity);
    }


    // #6978 / DEC-163 — an online class has a link instead of a room. The segment swaps Простір for the
    // link field, the host-typed capacity is not capped by any hall, and the create reaches the client
    // with Online + the trimmed link and NO hall.
    [Fact]
    public void OnlineClass_CreatesWithLinkAndNoHall_AndTheHostTypesCapacity()
    {
        var cut = RenderPage();

        SelectDiscipline(cut);
        SelectInstructor(cut);
        ChooseOnline(cut);

        Assert.Empty(cut.FindAll("[name='slot-hall']"));
        cut.Find("[name='slot-meeting-link']").Change("  https://meet.example.com/room-1  ");
        cut.Find("[name='slot-capacity-online']").Change("40");
        cut.Find("form").Submit();

        Assert.True(_scheduleClient.CreateCalled);
        Assert.Equal(ClassFormat.Online, _scheduleClient.LastFormat);
        Assert.Equal("https://meet.example.com/room-1", _scheduleClient.LastMeetingLink);
        Assert.Null(_scheduleClient.LastHallId);
        Assert.Equal(40, _scheduleClient.LastCapacity);
    }

    // DEC-171 — a one-seat session may be online too: no hall, the link, and the seat count stays locked at one
    // (the host-typed online capacity field is for groups).
    [Fact]
    public void OnlineIndividual_CreatesWithLinkAndNoHall_AtOneSeat()
    {
        var cut = RenderPage(type: "individual");

        SelectDiscipline(cut);
        SelectInstructor(cut);
        ChooseOnline(cut);

        Assert.Empty(cut.FindAll("[name='slot-hall']"));
        Assert.Empty(cut.FindAll("[name='slot-capacity-online']"));
        cut.Find("[name='slot-meeting-link']").Change("https://meet.example.com/one-to-one");
        cut.Find("form").Submit();

        Assert.True(_scheduleClient.CreateCalled);
        Assert.Equal(ScheduleEventType.Individual, _scheduleClient.LastCreateEventType);
        Assert.Equal(ClassFormat.Online, _scheduleClient.LastFormat);
        Assert.Equal("https://meet.example.com/one-to-one", _scheduleClient.LastMeetingLink);
        Assert.Null(_scheduleClient.LastHallId);
        Assert.Equal(1, _scheduleClient.LastCapacity);
    }

    [Fact]
    public void OnlineClass_WithoutALink_IsRefusedBeforeTheClientIsCalled()
    {
        var cut = RenderPage();

        SelectDiscipline(cut);
        SelectInstructor(cut);
        ChooseOnline(cut);
        cut.Find("form").Submit();

        Assert.False(_scheduleClient.CreateCalled);
        Assert.Contains("room link", cut.Find("p[role='status']").TextContent, StringComparison.OrdinalIgnoreCase);
    }

    // The default stays what it was: no segment touched, still a room — Online is opt-in.
    [Fact]
    public void InPersonClass_StillCreatesWithItsHall_AndNoLink()
    {
        var cut = RenderPage();

        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.Equal(ClassFormat.InPerson, _scheduleClient.LastFormat);
        Assert.Null(_scheduleClient.LastMeetingLink);
        Assert.NotNull(_scheduleClient.LastHallId);
    }

    // DEC-163 rule 5 — without Pro the refusal is a sentence AND a way out, never a bare error.
    [Fact]
    public void OnlineClass_WithoutPro_ShowsTheRefusalWithAnUpgradePath()
    {
        _scheduleClient.CreateErrorKey = "platform.pro_required";
        var cut = RenderPage();

        SelectDiscipline(cut);
        SelectInstructor(cut);
        ChooseOnline(cut);
        cut.Find("[name='slot-meeting-link']").Change("https://meet.example.com/room-1");
        cut.Find("form").Submit();

        var status = cut.Find("p[role='status']");
        Assert.Contains("Pro", status.TextContent);
        Assert.Equal("/admin/settings/billing/plans", status.QuerySelector("a")!.GetAttribute("href"));
    }

    // #12419 — the trip to the plans keeps what was typed: the same address, opened again in the same circuit, is filled as it was left, over the studio's own defaults.
    [Fact]
    public async Task ActivatePro_KeepsWhatWasTyped_OverTheStudioDefaults()
    {
        StudioDefaults(new ClassDefaults(ClassFormat.InPerson, null));
        _quotaClient.Answer = new OnlineWeekQuota(1, false, new DateOnly(2099, 1, 5), 1);
        var cut = RenderPage();
        SelectDiscipline(cut);
        SelectInstructor(cut);
        SetTitle(cut, "Вечірня практика");
        cut.Find("[name='slot-price']").Change("350");
        ChooseOnline(cut);
        cut.Find("[name='slot-meeting-link']").Change("https://meet.example.com/room-1");

        var nav = Services.GetRequiredService<NavigationManager>();
        var opened = nav.Uri;
        await cut.InvokeAsync(() => cut.FindComponent<FlowCreatePanel>().Instance.OnSave.InvokeAsync());
        Assert.EndsWith("/admin/settings/billing/plans", nav.Uri);
        nav.NavigateTo(opened);
        var back = RenderPage();

        back.WaitForAssertion(() => Assert.Equal("Вечірня практика", back.Find("h1.flow-create-title").TextContent.Trim()));
        Assert.Equal("350", back.Find("[name='slot-price']").GetAttribute("value"));
        Assert.Equal("https://meet.example.com/room-1", back.Find("[name='slot-meeting-link']").GetAttribute("value"));
        Assert.Contains("Ashtanga Mysore", back.Markup);
        Assert.Contains("Олена Ковальчук", back.Markup);
        Assert.Contains("Pro", back.FindComponent<FlowCreatePanel>().Instance.SaveLabel);
    }

    // #6957 / DEC-165 — the studio's default format and room link pre-fill a CREATE. A pre-fill, not a rule: the
    // values are ordinary form state, and a failed read leaves the form exactly as it was.
    private void StudioDefaults(ClassDefaults defaults)
    {
        var client = NSubstitute.Substitute.For<FlowOS.Web.Scheduling.IClassDefaultsClient>();
        client.GetForStudioAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(defaults);
        Services.AddSingleton(client);
    }

    private static bool HasSpacePicker(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        cut.FindAll(".op-label").Any(l => l.TextContent.Contains("Space"));

    [Fact]
    public void StudioDefaultOnline_OpensOnlineWithTheSavedLink_AndCreatesWithIt()
    {
        StudioDefaults(new ClassDefaults(ClassFormat.Online, "https://meet.example.com/studio-room"));
        var cut = RenderPage();

        Assert.False(HasSpacePicker(cut));
        Assert.Equal("https://meet.example.com/studio-room", cut.Find("[name='slot-meeting-link']").GetAttribute("value"));

        SelectDiscipline(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.Equal(ClassFormat.Online, _scheduleClient.LastFormat);
        Assert.Equal("https://meet.example.com/studio-room", _scheduleClient.LastMeetingLink);
    }

    [Fact]
    public async Task StudioDefaultOnline_TheHostCanStillSwitchToInPerson()
    {
        StudioDefaults(new ClassDefaults(ClassFormat.Online, "https://meet.example.com/studio-room"));
        var cut = RenderPage();
        var format = cut.FindComponents<FlowSegmented>().First(c => c.Instance.Items.Contains("Online"));

        await cut.InvokeAsync(() => format.Instance.ActiveIndexChanged.InvokeAsync(0));

        Assert.True(HasSpacePicker(cut));
        Assert.Empty(cut.FindAll("[name='slot-meeting-link']"));
    }

    // A saved room under an in-person default is offered, never applied silently: the form stays in person, and
    // choosing Online finds the link already there.
    [Fact]
    public void SavedLinkUnderAnInPersonDefault_StaysInPerson_AndIsWaitingWhenOnlineIsChosen()
    {
        StudioDefaults(new ClassDefaults(null, "https://meet.example.com/studio-room"));
        var cut = RenderPage();

        Assert.True(HasSpacePicker(cut));
        Assert.Empty(cut.FindAll("[name='slot-meeting-link']"));

        ChooseOnline(cut);

        Assert.Equal("https://meet.example.com/studio-room", cut.Find("[name='slot-meeting-link']").GetAttribute("value"));
    }

    [Fact]
    public void NoStoredDefault_OpensInPersonAsBefore()
    {
        StudioDefaults(ClassDefaults.None);
        var cut = RenderPage();

        Assert.True(HasSpacePicker(cut));
        Assert.Empty(cut.FindAll("[name='slot-meeting-link']"));
    }

    [Fact]
    public void AFailedDefaultsRead_LeavesTheFormAsItWas()
    {
        var client = NSubstitute.Substitute.For<FlowOS.Web.Scheduling.IClassDefaultsClient>();
        client.GetForStudioAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns<Task<ClassDefaults>>(_ => throw new InvalidOperationException("boom"));
        Services.AddSingleton(client);

        var cut = RenderPage();

        Assert.True(HasSpacePicker(cut));
    }

    private static void ChooseOnline(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        var format = cut.FindComponents<FlowSegmented>().First(c => c.Instance.Items.Contains("Online"));
        cut.InvokeAsync(() => format.Instance.ActiveIndexChanged.InvokeAsync(1)).GetAwaiter().GetResult();
    }


    // #6978 / DEC-163 slice 5 — a series carries the format too: one link for every occurrence, no hall.
    [Fact]
    public void OnlineSeries_CreatesWithOneLinkAndNoHall()
    {
        var cut = RenderPageWithActor(Guid.NewGuid(), type: "series");

        SelectDiscipline(cut);
        SelectInstructor(cut);
        ChooseOnline(cut);
        cut.Find("[name='slot-meeting-link']").Change("https://meet.example.com/series-room");
        cut.Find("[name='slot-capacity-online']").Change("25");
        cut.Find("form").Submit();

        Assert.True(_scheduleClient.SeriesCreated);
        Assert.Equal(ClassFormat.Online, _scheduleClient.LastSeriesFormat);
        Assert.Equal("https://meet.example.com/series-room", _scheduleClient.LastSeriesMeetingLink);
        Assert.Null(_scheduleClient.LastSeriesHallId);
    }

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

    // D52-N1 / #9332 (supersedes #2778's «roles never mix»): there is no hat to wear. A person who holds Host and Teacher, on the HOST's route
    // (/admin/schedule/new), is served the space's form — the series is theirs to create; teaching on their own is the other route (EventCreateModeSwitch).
    [Fact]
    public void HostHolder_WhoAlsoTeaches_OnTheHostRoute_KeepsTheRequestedSeries()
    {
        UseRealAuthorization();
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo("/admin/schedule/new?type=series");

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Owner-teaching"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim(ClaimTypes.Role, FlowOSRoles.Teacher),
            new Claim("tenant_id", _tenantId.ToString())
        ], "test"));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<CreateSlotPage>());

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name=series-count]")));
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

    // #7317 — the five-step wizard is dark behind Release.Scheduling.EventWizard. Both states are tested, because users meet the OFF one in production
    // until the owner flips it: off (the default) the flat form is unchanged; on, a CREATE shows the wizard instead; an EDIT keeps the flat form until its slice.
    [Fact]
    public void EventWizardFlag_Off_ShowsTheFlatForm_AndNoWizard()
    {
        var cut = RenderPage();

        Assert.NotEmpty(cut.FindAll("form"));
        Assert.Empty(cut.FindAll(".wiz"));
    }

    [Fact]
    public void EventWizardFlag_On_ACreateShowsTheWizard_NotTheFlatForm()
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.SchedulingEventWizard));

        var cut = RenderPage();

        Assert.NotEmpty(cut.FindAll(".wiz"));
        Assert.Empty(cut.FindAll("form"));
    }

    // #8461 — «Дублювати» stays on the flat form (the spec's «a path that works»): the wizard has no clone seed, so with the flag on a clone opened an EMPTY wizard.
    [Fact]
    public void EventWizardFlag_On_ACloneKeepsTheFlatForm_FilledFromTheSource()
    {
        WizardFlagOn();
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
        WizardFlagOn();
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
        WizardFlagOn();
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
        WizardFlagOn();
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
        WizardFlagOn();
        var id = Guid.NewGuid();
        _scheduleClient.SlotForEdit = EditableSlot(id, FakeScheduleAdminClient.DefaultSpaceId);

        var cut = RenderEditPage(id);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".wzr-note")));
        Assert.Empty(cut.FindAll(".edd"));
    }

    private void WizardFlagOn() => Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
        new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.SchedulingEventWizard));

    // ── #11720: «Дублювати» of a teacher's own class in a rented hall opens in the wizard as her own class ──

    private static SlotEditDto OwnRentedSlot(Guid id, Guid studio, Guid hall) =>
        EditableSlot(id, hall: null, start: new DateTimeOffset(2020, 1, 6, 16, 30, 0, TimeSpan.Zero)) with { Location = "Камерний зал", RentedStudioId = studio, RentedHallId = hall };

    private EventWizardHost OpenOwnClone(Guid actor, Guid id, Guid leasedStudio, Guid leasedHall)
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate(
            FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.SchedulingEventWizard, FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.SchedulingEventWizardSelf));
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

    // With the personal path off nothing is read on its behalf: the clone behaves as it did.
    [Fact]
    public void EventWizardSelf_WithTheFlagOff_TheCloneReadsNothingAsThePersonsOwn()
    {
        WizardFlagOn();
        Services.GetRequiredService<NavigationManager>().NavigateTo($"/admin/schedule/new?from={Guid.NewGuid()}");

        var cut = RenderPage(actorId: Guid.NewGuid());

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".wiz")));
        Assert.Equal(0, _scheduleClient.VenuelessReads);
    }

    private void WizardSelfOn() => Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(new OnlyReleaseFlagGate(
        FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.SchedulingEventWizard, FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.SchedulingEventWizardSelf));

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
        WizardFlagOn();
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
        WizardFlagOn();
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
        WizardFlagOn();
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
        WizardFlagOn();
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
        WizardFlagOn();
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
        WizardFlagOn();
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
        WizardFlagOn();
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
        WizardFlagOn();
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
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.SchedulingEventWizard));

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
        WizardFlagOn();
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
        WizardFlagOn();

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
            FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.SchedulingEventWizard, FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.SchedulingEventWizardSelf));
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
            FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.SchedulingEventWizard, FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.SchedulingEventWizardSelf));
        Services.AddSingleton<FlowOS.Web.Leasing.IHostLeaseClient>(new FixedHostLeaseClient(Guid.NewGuid(), actor, hallId: null, studioName: "Студія"));

        var cut = RenderPage(actorId: actor);

        Assert.Empty(cut.FindComponent<EventWizardHost>().Instance.Rentals);
    }

    // With the flag OFF the page reads no rentals at all: the personal path does not exist, and nothing is asked on its behalf.
    [Fact]
    public void EventWizardSelf_WithTheFlagOff_ThePageReadsNoRentals()
    {
        var actor = Guid.NewGuid();
        WizardFlagOn();                                           // the wizard on, the personal path NOT
        Services.AddSingleton<FlowOS.Web.Leasing.IHostLeaseClient>(new FixedHostLeaseClient(Guid.NewGuid(), actor, Guid.NewGuid(), "Зал", "Студія"));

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
        WizardFlagOn();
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
    public async Task EventWizardReopenedDraft_WithTheFlagOff_ReadsNoDraft()
    {
        var actor = Guid.NewGuid();
        var draftId = Guid.NewGuid();
        var requests = Substitute.For<FlowOS.Web.Scheduling.IHostingRequestClient>();
        Services.AddSingleton(requests);

        var cut = RenderPageWithActor(actor, url: $"/admin/schedule/new?draft={draftId}");

        await requests.DidNotReceiveWithAnyArgs().GetRequestDraftAsync(default, default, default);
        Assert.Empty(cut.FindAll(".wiz"));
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
        WizardFlagOn();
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
            ? [FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.SchedulingEventWizard, FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.SchedulingEventWizardSelf]
            : [FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.SchedulingEventWizard]));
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

    // With the personal path off there is nothing this wizard could save for them: the page says so (#4796) instead of drawing keys that do nothing.
    [Fact]
    public void ATeacherWithNoStudio_WithThePersonalPathOff_IsNotGivenAWizardThatCannotSave()
    {
        var (cut, _, _) = RenderWizardWithNoStudio(selfPath: false);

        Assert.Empty(cut.FindComponents<EventWizardHost>());
        Assert.Equal("/practitioner/collaborations", cut.Find("a.flow-btn-link").GetAttribute("href"));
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

    // #2507 — a discipline is now required to create/edit a class; select one via the real washi
    // select before submitting so the save path runs. Mirrors Should_Pass_Selected_Discipline_Slug_To_CreateSlot.
    // #2534 — a class happens somewhere. The dock's key is inert without a space, and a direct form
    // submit is refused with a message rather than a crash. Same shape as the discipline rule (#2507).
    [Fact]
    public void Should_Not_Create_When_No_Space_Selected()
    {
        // #2825 — a hall is now preselected in create mode whenever the roster is non-empty, and
        // OptionPicker's Required chip row renders no "clear" chip to un-pick it (TS-001 correctly
        // reflects Required, unlike the old native <select>'s emptiable value). Seed NO halls instead,
        // so nothing is ever preselected — reaching the same no-space state the server-side guard
        // defends (e.g. a direct form submit with the space never chosen).
        _scheduleClient.NoHalls = true;
        var cut = RenderPage();

        SelectDiscipline(cut);
        cut.Find("form").Submit();

        Assert.False(_scheduleClient.CreateCalled);
        Assert.Contains("Choose a space", cut.Markup);
    }

    // #3261 — a class is taught by someone. Same shape as the space rule above: nothing is preselected
    // (who teaches is a decision, not a default), so a submit without a choice is refused with a message.
    [Fact]
    public void Should_Not_Create_When_No_Instructor_Selected()
    {
        var cut = RenderPage();

        SelectDiscipline(cut);
        SelectSpace(cut);
        cut.Find("form").Submit();

        Assert.False(_scheduleClient.CreateCalled);
        Assert.Contains("Choose a teacher", cut.Markup);
    }

    // #3261 — and the chosen one actually reaches the command; a required field the save silently drops
    // would pass the refusal test above while storing nothing.
    [Fact]
    public void Should_Pass_Selected_Instructor_To_CreateSlot()
    {
        var cut = RenderPage();

        SelectDiscipline(cut);
        SelectSpace(cut);
        SelectInstructor(cut);
        cut.Find("form").Submit();

        Assert.True(_scheduleClient.CreateCalled);
        Assert.Equal(FakeStudioInstructorClient.DefaultInstructorId, _scheduleClient.LastInstructorId);
    }

    // #3261 — a studio with nobody on the roster must not face a required field it cannot fill. The
    // affordance is inline (unlike the space-less Teacher's whole-panel swap, #2763). #7170: it opens a sheet
    // over the form rather than navigating, so everything already typed is kept.
    [Fact]
    public void AnEmptyRoster_OffersToAddATeacher_AndOpensASheetInsteadOfLeavingTheForm()
    {
        _instructorClient.NoInstructors = true;

        var cut = RenderPage();
        var navigation = Services.GetRequiredService<NavigationManager>();
        var before = navigation.Uri;

        Assert.DoesNotContain("/practitioner/instructors/new", cut.Markup);
        cut.FindAll("a.op-static-link").First(a => a.TextContent.Contains("Add a teacher")).Click();

        Assert.Equal(before, navigation.Uri);
        Assert.Contains("New teacher", cut.Markup);
        Assert.NotEmpty(cut.FindAll("[name='quick-instructor-name'], #quick-instructor-name"));
    }

    // #12412 — online is open without Pro: the server allows a limited number a week (DEC-222), so the form never locks the segment. The indicator «Ліміт» says what is left.
    [Fact]
    public void WithoutPro_AFreeWeek_LeavesOnlineOpen_ShowsTheStudiosLimit_AndSaves()
    {
        WithoutPro();
        _quotaClient.Answer = new OnlineWeekQuota(1, true, new DateOnly(2099, 1, 5));
        var cut = RenderPage();
        Assert.Empty(cut.FindAll(".seg-locked"));
        Assert.Empty(cut.FindAll(".wzq-btn")); // an offline class is not limited

        SelectDiscipline(cut);
        SelectInstructor(cut);
        ChooseOnline(cut);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".wzq-btn")));
        cut.Find("[name='slot-meeting-link']").Change("https://meet.example.com/room-1");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.True(_scheduleClient.CreateCalled));
        Assert.Equal(ClassFormat.Online, _scheduleClient.LastFormat);
        // The week is the studio's, and a one-off class is asked about as one start.
        Assert.All(_quotaClient.Asked, asked => Assert.Equal(_tenantId, asked.Tenant!.Value.Value));
        Assert.Null(_quotaClient.Asked[^1].Series);
    }

    // D17-Q4 — a taken week turns the save key into «Активувати Pro», which leads to the studio's plans.
    [Fact]
    public async Task ATakenWeek_TurnsTheSaveKeyIntoActivatePro()
    {
        _quotaClient.Answer = new OnlineWeekQuota(1, false, new DateOnly(2099, 1, 5), 1);
        var cut = RenderPage();
        var panel = cut.FindComponent<FlowCreatePanel>();
        var save = panel.Instance.SaveLabel;

        ChooseOnline(cut);

        cut.WaitForAssertion(() => Assert.NotEqual(save, panel.Instance.SaveLabel));
        Assert.Contains("Pro", panel.Instance.SaveLabel);
        await cut.InvokeAsync(() => panel.Instance.OnSave.InvokeAsync());
        Assert.EndsWith("/admin/settings/billing/plans", Services.GetRequiredService<NavigationManager>().Uri);
        Assert.False(_scheduleClient.CreateCalled);

        ChooseFormat(cut, 0);
        cut.WaitForAssertion(() => Assert.Equal(save, panel.Instance.SaveLabel));
    }

    // D17-Q5 — a series is asked about as its anchor and shape, and asked again whenever either changes.
    [Fact]
    public async Task ASeries_AsksWithItsShape_AndAgainWhenTheShapeOrStartChanges()
    {
        var cut = RenderPage(type: "series");
        ChooseOnline(cut);
        cut.WaitForAssertion(() => Assert.Equal(new OnlineWeekSeries(RecurrenceFrequency.Weekly, 8, null), _quotaClient.Asked[^1].Series));

        cut.Find("[name='series-count']").Change("3");
        cut.WaitForAssertion(() => Assert.Equal(3, _quotaClient.Asked[^1].Series!.OccurrenceCount));

        var frequency = cut.FindComponents<FlowSegmented>().First(c => c.Instance.Items.Contains("Monthly"));
        await cut.InvokeAsync(() => frequency.Instance.ActiveIndexChanged.InvokeAsync(1));
        cut.WaitForAssertion(() => Assert.Equal(RecurrenceFrequency.Monthly, _quotaClient.Asked[^1].Series!.Frequency));

        var endMode = cut.FindComponents<FlowSegmented>().First(c => c.Instance.Label == "Ends");
        await cut.InvokeAsync(() => endMode.Instance.ActiveIndexChanged.InvokeAsync(1));
        cut.Find("[name='series-until']").Change("2099-03-01");
        cut.WaitForAssertion(() => Assert.NotNull(_quotaClient.Asked[^1].Series!.UntilUtc));

        var asked = _quotaClient.Asked.Count;
        PickAnyDate(cut);
        cut.WaitForAssertion(() => Assert.True(_quotaClient.Asked.Count > asked));
    }

    [Fact]
    public async Task ChangingTheTypeToASeries_AsksAgainWithItsShape()
    {
        var cut = RenderPage();
        ChooseOnline(cut);
        cut.WaitForAssertion(() => Assert.Null(_quotaClient.Asked[^1].Series));

        var type = cut.FindComponents<OptionPicker<string>>().First(c => c.Instance.Name == "slot-type");
        await cut.InvokeAsync(() => type.Instance.ValueChanged.InvokeAsync("series"));

        cut.WaitForAssertion(() => Assert.NotNull(_quotaClient.Asked[^1].Series));
    }

    [Fact]
    public void AStudioDefaultOnline_ReadsTheLimitOnOpen()
    {
        StudioDefaults(new ClassDefaults(ClassFormat.Online, "https://meet.example.com/studio-room"));
        _quotaClient.Answer = new OnlineWeekQuota(1, true, new DateOnly(2099, 1, 5));

        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".wzq-btn")));
    }

    [Fact]
    public void AFailedLimitRead_ShowsNothingAndBlocksNothing()
    {
        _quotaClient.Failure = new HttpRequestException("down");
        var cut = RenderPage();
        var save = cut.FindComponent<FlowCreatePanel>().Instance.SaveLabel;

        ChooseOnline(cut);

        Assert.NotEmpty(_quotaClient.Asked);
        Assert.Empty(cut.FindAll(".wzq-btn"));
        Assert.Equal(save, cut.FindComponent<FlowCreatePanel>().Instance.SaveLabel);
    }

    // The server counts again at the save: its refusal carries the way out too.
    [Fact]
    public void TheWeeklyLimitRefusal_CarriesTheUpgradePath()
    {
        _scheduleClient.CreateErrorKey = "platform.quota_exceeded.online_classes";
        var cut = RenderPage();

        SelectDiscipline(cut);
        SelectInstructor(cut);
        ChooseOnline(cut);
        cut.Find("[name='slot-meeting-link']").Change("https://meet.example.com/room-1");
        cut.Find("form").Submit();

        Assert.Equal("/admin/settings/billing/plans", cut.Find("p[role='status'] a").GetAttribute("href"));
    }

    private static void ChooseFormat(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, int index)
    {
        var format = cut.FindComponents<FlowSegmented>().First(c => c.Instance.Items.Contains("Online"));
        cut.InvokeAsync(() => format.Instance.ActiveIndexChanged.InvokeAsync(index)).GetAwaiter().GetResult();
    }

    private static void PickAnyDate(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        cut.Find("button.dtf-trigger").Click();
        cut.FindAll("button.dtf-day:not([disabled]):not(.dtf-day--other)").Last().Click();
    }

    private void WithoutPro()
    {
        var billing = NSubstitute.Substitute.For<FlowOS.Web.Billing.ISubscriptionBillingClient>();
        billing.GetForTenantAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult(
            new FlowOS.Web.Billing.SubscriptionBillingView(
                FlowOS.Web.Billing.SubscriptionViewState.Free, null, null, null, null, null, CancelRequested: false, GrantsPro: false)));
        Services.AddScoped(_ => billing);
    }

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

    // #7208 — Save reports EVERY missing required field at once; the dock key stays live (#3650).
    [Fact]
    public void SavingWithNothingChosen_ReportsDisciplineAndTeacher_Together()
    {
        var cut = RenderPage();

        cut.Find("form").Submit();

        var status = cut.Find("p[role='status']").TextContent;
        Assert.Contains("Choose a discipline", status);
        Assert.Contains("Choose a teacher", status);
        Assert.False(_scheduleClient.CreateCalled);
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
            12, FakeScheduleAdminClient.DefaultSpaceId, "Ashtanga Mysore", null, "BookingOpen", null, null,
            FakeStudioInstructorClient.DefaultInstructorId);

        var cut = RenderEditPage(slotId);

        // The single-entry roster renders as OptionPicker's Static mode — its value shows as the
        // resolved option's OWN label, not a raw id, so the assertion reads the same fact by name.
        var opField = cut.FindAll(".op-label").First(l => l.TextContent.Contains("Teacher")).ParentElement!;
        Assert.Equal("Олена Ковальчук", opField.QuerySelector(".op-static-value")!.TextContent);
    }

    // page-canon §6c C — the space's declaration INFORMS; it never forbids. Scheduling a practice the
    // space does not welcome shows a note AND still saves. This is deliberately the opposite of the
    // student's own hard filter (§6c A): your own choice filters FOR you; a host's declaration only
    // informs another human. A test that asserted a refusal here would be enforcing the wrong law.
    [Fact]
    public void AMismatchedPractice_IsSaidAndStillSaved()
    {
        var cut = RenderPage();

        SelectDiscipline(cut, "Ashtanga Mysore");
        SelectSpace(cut, FakeScheduleAdminClient.HathaOnlySpaceId);   // welcomes Hatha only
        SelectInstructor(cut);

        Assert.Contains("does not list", cut.Markup);   // it is SAID

        cut.Find("form").Submit();

        Assert.True(_scheduleClient.CreateCalled);      // and it is NOT refused
    }

    // #3304 — the event type is chosen INSIDE the form now (the feed/calendar create-menu is retired),
    // and the selected type drives the controls: a series reveals its recurrence block.
    [Fact]
    public void Should_Offer_The_Event_Type_Inside_The_Form_AndLetItDriveTheControls()
    {
        var cut = RenderPage();

        var options = TypeOpField(cut).QuerySelectorAll(".opt-chip").Select(c => c.TextContent.Trim()).ToList();
        Assert.Equal(["Class", "Class series", "Masterclass", "Individual"], options);

        // A one-off class has no recurrence config; picking «Серія» reveals it in place.
        Assert.Empty(cut.FindAll("input[name=series-count]"));
        SelectType(cut, "series");
        Assert.NotEmpty(cut.FindAll("input[name=series-count]"));
    }

    // An entry point may still PRESELECT the type — a ?type= link lands on a form already set to it —
    // but it no longer decides: the control is there and the host can change their mind without backing out.
    [Fact]
    public void Should_Preselect_The_Type_From_The_Query_String()
    {
        var cut = RenderPageAs(FlowOSRoles.Host, type: "masterclass");

        Assert.Equal("masterclass", SelectedType(cut));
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

    // #3304 — the composed default name «<дисципліна> · <викладач>», assembled from the two required
    // fields above the title. It fills a field the host would otherwise type by hand every time.
    [Fact]
    public void Should_Compose_Default_Title_From_Discipline_And_Instructor()
    {
        var cut = RenderPage();

        SelectDiscipline(cut);
        SelectInstructor(cut);

        Assert.Equal("Ashtanga Mysore · Олена Ковальчук", TitleValue(cut));
    }

    // Discipline alone is a usable class name; a teacher alone is not (a person's name is not a class),
    // so the discipline is what gates composition and the teacher is appended once known.
    [Fact]
    public void Should_Compose_Default_Title_From_Discipline_Alone_Until_An_Instructor_Is_Chosen()
    {
        var cut = RenderPage();

        SelectInstructor(cut);
        Assert.Equal(string.Empty, TitleValue(cut));

        SelectDiscipline(cut);
        Assert.Equal("Ashtanga Mysore · Олена Ковальчук", TitleValue(cut));
    }

    // The rule that makes it a suggestion rather than an imposition: once the host names the class
    // themselves, changing a dropdown must not rename it under them.
    [Fact]
    public void Should_Not_Overwrite_A_Title_The_Host_Typed_Themselves()
    {
        var cut = RenderPage();

        SelectDiscipline(cut);
        SetTitle(cut, "Ранкова практика");
        SelectInstructor(cut);

        Assert.Equal("Ранкова практика", TitleValue(cut));
    }

    // ...and the other half of that rule: clearing the field hands it back to the form. An empty
    // REQUIRED field with the composed name one keystroke away helps nobody — leaving the host stranded
    // on a validation error they did not ask for is the failure mode this prevents.
    [Fact]
    public void Should_Restore_The_Composed_Title_When_The_Host_Clears_The_Field()
    {
        var cut = RenderPage();

        SelectDiscipline(cut);
        SelectInstructor(cut);
        SetTitle(cut, "Ранкова практика");
        SetTitle(cut, string.Empty);

        Assert.Equal("Ashtanga Mysore · Олена Ковальчук", TitleValue(cut));
    }

    // #3304 — a class with no cover of its own is not imageless: it happens in a room, and the room has a
    // photo. The tile shows it, with a note saying where it came from, so the host sees what students will.
    [Fact]
    public void Should_Show_The_Halls_Photo_As_The_Cover_When_None_Is_Chosen()
    {
        var cut = RenderPage();

        SelectSpace(cut, FakeScheduleAdminClient.PhotographedSpaceId);
        ExpandAccordion(cut, "Appearance"); // #5844 — Обкладинка now lives inside the Оформлення accordion

        Assert.Contains(FakeScheduleAdminClient.PhotographedSpacePhoto, cut.Markup);
        Assert.Contains("the space's photo will be shown", cut.Markup);
    }

    // The control, and the reason the placeholder still exists: no cover AND no hall photo is the one
    // case with genuinely nothing to show. Without this the test above would also pass on a page that
    // showed the note unconditionally.
    [Fact]
    public void Should_Keep_The_Placeholder_When_Neither_A_Cover_Nor_A_Hall_Photo_Exists()
    {
        var cut = RenderPage();

        SelectSpace(cut);
        ExpandAccordion(cut, "Appearance"); // #5844

        Assert.Contains("cs-cover-placeholder", cut.Markup);
        Assert.DoesNotContain("the space's photo will be shown", cut.Markup);
    }

    // The trap this whole design avoids, asserted rather than trusted: the inherited photo is SHOWN, never
    // SAVED. If it were seeded into the preview field the save reads, the first edit of any class would
    // persist the room's photo onto the slot — and re-photographing the hall would then strand every
    // earlier event on a stale copy, with nothing in the UI admitting a copy had been taken.
    [Fact]
    public void Should_Not_Save_The_Inherited_Hall_Photo_Onto_The_Slot()
    {
        var cut = RenderPage();

        SelectDiscipline(cut);
        SelectSpace(cut, FakeScheduleAdminClient.PhotographedSpaceId);
        SelectInstructor(cut);
        ExpandAccordion(cut, "Appearance"); // #5844

        // The inherited photo is on screen at the moment of saving — this is the exact state that would
        // leak it if the preview and the save shared one field.
        Assert.Contains(FakeScheduleAdminClient.PhotographedSpacePhoto, cut.Markup);

        cut.Find("form").Submit();

        Assert.True(_scheduleClient.CreateCalled);
        Assert.Null(_scheduleClient.LastCoverImageUrl);
    }

    // #5844 — Учасники renders as a FlowAccordion, collapsed by default in create mode, with a live
    // "· N" count in its own header (component-canon §4a's Editing-surface accordion entry).
    [Fact]
    public void ParticipantsAccordion_CollapsedByDefault_WithLiveCountInHeader()
    {
        var clientId = Guid.NewGuid();
        _crmClient.ClientsByTenant[_tenantId] = [SeedClient(clientId, "Marta", "Doroshenko")];

        var cut = RenderPage();

        var header = cut.FindAll("button.fac-head").First(b => b.TextContent.Contains("Participants"));
        Assert.Equal("false", header.GetAttribute("aria-expanded"));
        Assert.Contains("· 0", header.TextContent);
        Assert.Empty(cut.FindAll("button.fp-add"));

        AddParticipantViaPicker(cut, "Marta");

        header = cut.FindAll("button.fac-head").First(b => b.TextContent.Contains("Participants"));
        Assert.Equal("true", header.GetAttribute("aria-expanded"));
        Assert.Contains("· 1", header.TextContent);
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

    // #5844 — Тривалість drives Кінець (Start + duration); moving Початок keeps the SAME duration
    // rather than the old fixed "+1h", and the computed «до HH:MM» hint reflects it.
    [Fact]
    public void DurationSelect_RecomputesEndTime_WhenStartMoves()
    {
        var cut = RenderPage();

        // Pin Початок to a known time first — SetDefaultTimes seeds "the next full hour in studio
        // time", which is whatever real time the test happens to run at, not a fixed value.
        TimeFieldTestHelper.PickTime(cut, "slot-start-time", "09", "00");

        ClickDurationChip(cut, "90");
        Assert.Contains("until 10:30", cut.Markup); // 09:00 + 90 minutes

        TimeFieldTestHelper.PickHour(cut, "slot-start-time", "14");
        Assert.Contains("until 15:30", cut.Markup); // same 90-minute duration, moved with Start
    }

    // TS-001 §3 N1 — Тривалість is a page-local `.opt-inline`/`.opt-chip` row (app.css), not an
    // OptionPicker; "90 хв" in the studio's Ukrainian UI reads "90 min" under the English resx this
    // suite runs against (CreateSlot.DurationMinutes = "{0} min").
    private static void ClickDurationChip(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string minutes)
    {
        var opField = cut.FindAll(".cs-duration-label").First().ParentElement!;
        opField.QuerySelectorAll(".opt-chip").First(c => c.TextContent.Contains($"{minutes} min")).Click();
    }

    // #5844 — the manual override reveals the raw Кінець picker and decouples End from the duration
    // derivation; turning it back off recomputes End from the currently-selected duration again.
    [Fact]
    public void ManualEndOverride_RevealsRawEndPicker_AndRecomputesOnDisable()
    {
        var cut = RenderPage();

        TimeFieldTestHelper.PickTime(cut, "slot-start-time", "09", "00");

        var triggersBefore = cut.FindAll("button.dtf-trigger").Count;

        cut.FindAll("button").First(b => b.TextContent.Contains("change manually", StringComparison.OrdinalIgnoreCase)).Click();
        Assert.Equal(triggersBefore + 1, cut.FindAll("button.dtf-trigger").Count);

        cut.FindAll("button").First(b => b.TextContent.Contains("Duration", StringComparison.OrdinalIgnoreCase)).Click();
        Assert.Equal(triggersBefore, cut.FindAll("button.dtf-trigger").Count);
        Assert.Contains("until 10:00", cut.Markup); // back to the default 60-minute duration, from 09:00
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

    // Add a participant through the FlowClientPicker: open the picker via the §4a add-row, run the
    // CRM search, then click the chosen client's Select action. Mirrors GamificationPageTests.
    private void AddParticipantViaPicker(
        IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string clientName)
    {
        ExpandAccordion(cut, "Participants");

        // The add-row toggles the picker; only open it if the search field isn't already showing
        // (the picker stays open between picks so several participants can be added).
        if (cut.FindAll("input[name=client-picker-search]").Count == 0)
            cut.Find("button.fp-add").Click();

        cut.FindAll("button").First(b => b.TextContent.Contains("Search", StringComparison.OrdinalIgnoreCase)).Click();
        cut.WaitForAssertion(() => Assert.Contains(clientName, cut.Markup));
        // #6184 — FlowClientPicker's results are washi list-rows (.fep-result) now, not FlowDataGrid <tr>s.
        var row = cut.FindAll(".fep-result").First(r => r.TextContent.Contains(clientName));
        row.QuerySelector(".fep-result-btn")!.Click();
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
        public Task<ClientDto> SetClientNoteAsync(TenantId tenantId, Guid clientId, string? note, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<string> InviteClientAsStudentAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ClientDto?> GetClientByActorAsync(TenantId tenantId, Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<ClientDto?>(null);

        public Task<IReadOnlyList<(TenantId TenantId, Guid ClientId, string TenantName)>> GetStudiosWhereActorIsClientAsync(Guid actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<(TenantId, Guid, string)>>([]);
    }

    private static ClientDto SeedClient(Guid id, string firstName, string lastName) =>
        new(id, firstName, lastName, $"{firstName.ToLowerInvariant()}@example.com", null, "Active", GdprConsentGiven: true, IsErased: false);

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
