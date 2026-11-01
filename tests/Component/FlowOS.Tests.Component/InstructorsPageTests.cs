using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #3335 — the roster that makes a created instructor visible. Before it, the create flow persisted the
// instructor but navigated to a page (venues) that never listed instructors, so it read as "nothing happened".
public sealed class InstructorsPageTests : FlowOSTestContext
{
    private readonly FakeStudioInstructorClient _client = new();
    private readonly FakeCollaborationClient _collaborations = new();
    private readonly Guid _tenantId = Guid.NewGuid();

    public InstructorsPageTests()
    {
        Services.AddSingleton<IStudioInstructorClient>(_client);
        // #5505 — overrides FlowOSTestContext's NullCollaborationClient, which reports no live
        // collaborations and so would offer no end affordance at all.
        Services.AddSingleton<ICollaborationClient>(_collaborations);
    }

    // #8849 / D52-C8 (board LeadersCreated) — the instructor form returns here naming the instructor it made: that card is drawn highlighted and one toast says «Створено», with no action:
    // a card has no detail to open (owner 2026-10-27).
    [Fact]
    public void AnInstructorJustCreated_IsHighlighted_AndToastedWithoutAnAction()
    {
        var made = new StudioInstructorDto(Guid.NewGuid(), "Sofia Tkachuk", null);
        _client.Roster = [new StudioInstructorDto(Guid.NewGuid(), "Olena Koval", null), made];
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(nav.GetUriWithQueryParameter("created", made.Id));

        var cut = RenderPage(_tenantId);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ins-card--created")));
        Assert.Contains("Sofia Tkachuk", cut.Find(".ins-card--created").TextContent);
        var toast = Services.GetRequiredService<ShellNotices>().Toast;
        Assert.NotNull(toast);
        Assert.Null(toast!.ActionLabel);
    }

    [Fact]
    public void Lists_The_Tenant_Instructors()
    {
        _client.Roster =
        [
            new StudioInstructorDto(Guid.NewGuid(), "Olena Koval", null),
            new StudioInstructorDto(Guid.NewGuid(), "Ihor Tkachenko", null),
        ];

        var cut = RenderPage(_tenantId);

        cut.WaitForAssertion(() =>
        {
            var names = cut.FindAll(".ins-name");
            Assert.Equal(2, names.Count);
            Assert.Contains(names, n => n.TextContent.Contains("Olena Koval"));
            Assert.Contains(names, n => n.TextContent.Contains("Ihor Tkachenko"));
        });
        Assert.Equal(_tenantId, _client.LastListTenantId.Value);
    }

    // #3336 — an instructor with an uploaded avatar renders the image, not the placeholder glyph; one
    // with none still gets the pre-#3336 placeholder — the roster must not force a face on nobody.
    [Fact]
    public void Instructor_With_AvatarUrl_Renders_Image_Not_Placeholder()
    {
        _client.Roster =
        [
            new StudioInstructorDto(Guid.NewGuid(), "Olena Koval", null, "/media/olena-avatar"),
            new StudioInstructorDto(Guid.NewGuid(), "Ihor Tkachenko", null, null),
        ];

        var cut = RenderPage(_tenantId);

        cut.WaitForAssertion(() =>
        {
            var images = cut.FindAll("img.ins-avatar-img");
            Assert.Single(images);
            Assert.Equal("/media/olena-avatar", images[0].GetAttribute("src"));
            // Ihor has no avatar — one placeholder glyph remains for him.
            Assert.Single(cut.FindAll("span.ins-avatar"));
        });
    }

    [Fact]
    public void Empty_Roster_Shows_Empty_State_With_Add_Cta()
    {
        _client.Roster = [];

        var cut = RenderPage(_tenantId);

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".ins-card"));
            Assert.NotEmpty(cut.FindAll(".ins-add-cta"));
        });
    }

    [Fact]
    public void Load_Failure_Shows_A_Retryable_Error_Not_A_Crash()
    {
        // The sibling Web clients still carry the ADR-0014 circuit-scope DbContext race; a load throw must
        // degrade to a retryable error state, never bubble to the ErrorBoundary crash banner.
        _client.ThrowOnList = true;

        var cut = RenderPage(_tenantId);

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".ins-card"));
            var retry = cut.FindAll(".ins-add-cta");
            Assert.NotEmpty(retry);
        });

        // retry after the transient failure clears reloads the roster
        _client.ThrowOnList = false;
        _client.Roster = [new StudioInstructorDto(Guid.NewGuid(), "Recovered Teacher", null)];
        cut.Find(".ins-add-cta").Click();

        cut.WaitForAssertion(() =>
            Assert.Contains(cut.FindAll(".ins-name"), n => n.TextContent.Contains("Recovered Teacher")));
    }

    [Fact]
    public void Add_Key_Navigates_To_The_Create_Form()
    {
        _client.Roster = [];
        var cut = RenderPage(_tenantId);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ins-add")));
        cut.Find(".ins-add").Click();

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith("/practitioner/instructors/new", nav.Uri);
    }

    // #4750 — the scoped delete affordance appears only on an unlinked row (a linked row is a real,
    // consented person, DEC-032, and the aggregate's own MarkDeleted refuses it).
    [Fact]
    public void Delete_Button_Appears_Only_On_Unlinked_Rows()
    {
        _client.Roster =
        [
            new StudioInstructorDto(Guid.NewGuid(), "Unlinked Placeholder", null),
            new StudioInstructorDto(Guid.NewGuid(), "Linked Teacher", Guid.NewGuid()),
        ];

        var cut = RenderPage(_tenantId);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ins-del")));
    }

    // #4850 — DEC-032 is a deliberate consent gate, not a defect; the note is what tells the studio an
    // unlinked row never reaches the student feed or either public surface, instead of leaving it silent.
    [Fact]
    public void Unlinked_Note_Appears_Only_On_Unlinked_Rows()
    {
        _client.Roster =
        [
            new StudioInstructorDto(Guid.NewGuid(), "Unlinked Placeholder", null),
            new StudioInstructorDto(Guid.NewGuid(), "Linked Teacher", Guid.NewGuid()),
        ];

        var cut = RenderPage(_tenantId);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ins-unlinked-note")));
    }

    [Fact]
    public void Delete_Confirm_Removes_The_Row_On_Success()
    {
        var instructorId = Guid.NewGuid();
        _client.Roster = [new StudioInstructorDto(instructorId, "Дар'я", null)];
        var cut = RenderPage(_tenantId);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ins-del")));

        cut.Find(".ins-del").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ins-confirm-acts button.destructive")));
        cut.Find(".ins-confirm-acts button.destructive").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Empty(cut.FindAll(".ins-card"));
            Assert.Empty(cut.FindAll(".ins-confirm h3"));
        });
        Assert.Equal(instructorId, _client.LastDeletedInstructorId);
    }

    [Fact]
    public void Delete_Confirm_Shows_An_Error_When_The_Server_Refuses()
    {
        // The row changed state (linked, or assigned to a slot) between the roster load and this click —
        // scheduling.instructor_delete_referenced / _requires_unlinked. Must degrade to an inline error,
        // never a crash, and the row must stay in the roster.
        _client.ThrowOnDelete = true;
        _client.Roster = [new StudioInstructorDto(Guid.NewGuid(), "Дар'я", null)];
        var cut = RenderPage(_tenantId);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ins-del")));

        cut.Find(".ins-del").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ins-confirm-acts button.destructive")));
        cut.Find(".ins-confirm-acts button.destructive").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".ins-error"));
            Assert.NotEmpty(cut.FindAll(".ins-card"));
            // TelegramSettingsBody's ConfirmRevokeAsync convention: keep the dialog's pending state on
            // failure (never close it) so the host can retry without re-opening — the dialog's own
            // title (rendered only while _pendingDelete is set) must still be there.
            Assert.NotEmpty(cut.FindAll(".ins-confirm h3"));
        });
    }

    // ── #5505 · the studio's own way out of a collaboration ─────────────────────────────

    // Mutually exclusive with the delete affordance, BY ROW STATE: a placeholder may be deleted, a
    // consented person may not — what a studio may end is the collaboration.
    [Fact]
    public void End_Button_Appears_Only_On_A_Linked_Row_With_A_Live_Collaboration()
    {
        var linkedActor = Guid.NewGuid();
        _client.Roster =
        [
            new StudioInstructorDto(Guid.NewGuid(), "Unlinked Placeholder", null),
            new StudioInstructorDto(Guid.NewGuid(), "Linked Teacher", linkedActor),
        ];
        _collaborations.Live = [Collaboration(Guid.NewGuid(), linkedActor)];

        var cut = RenderPage(_tenantId);

        cut.WaitForAssertion(() =>
        {
            Assert.Single(cut.FindAll(".ins-end"));
            Assert.Single(cut.FindAll(".ins-del"));
        });
    }

    // A key that would be refused must not be offered (#2520). A row can be linked while its
    // collaboration is already Ended — the unlink runs asynchronously through the outbox — so "linked"
    // alone is not the condition.
    [Fact]
    public void Linked_Row_With_No_Live_Collaboration_Offers_Nothing()
    {
        _client.Roster = [new StudioInstructorDto(Guid.NewGuid(), "Linked Teacher", Guid.NewGuid())];
        _collaborations.Live = [];

        var cut = RenderPage(_tenantId);

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ins-name")));
        Assert.Empty(cut.FindAll(".ins-end"));
        Assert.Empty(cut.FindAll(".ins-del"));
    }

    // The secondary read failing must cost the row action, never the roster.
    [Fact]
    public void Collaboration_Lookup_Failure_Still_Renders_The_Roster()
    {
        _client.Roster = [new StudioInstructorDto(Guid.NewGuid(), "Linked Teacher", Guid.NewGuid())];
        _collaborations.ThrowOnList = true;

        var cut = RenderPage(_tenantId);

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ins-name")));
        Assert.Empty(cut.FindAll(".ins-end"));
        Assert.Empty(cut.FindAll(".ins-error"));
    }

    [Fact]
    public void Confirm_Is_Held_Until_A_Reason_Is_Chosen()
    {
        var linkedActor = Guid.NewGuid();
        _client.Roster = [new StudioInstructorDto(Guid.NewGuid(), "Linked Teacher", linkedActor)];
        _collaborations.Live = [Collaboration(Guid.NewGuid(), linkedActor)];

        var cut = RenderPage(_tenantId);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ins-end")));
        cut.Find(".ins-end").Click();

        cut.WaitForAssertion(() =>
            Assert.True(cut.Find(".ins-confirm-acts button.destructive").HasAttribute("disabled")));
        Assert.Null(_collaborations.LastEndedId);
    }

    // The roster row SURVIVES: only the person's link to it goes, and asynchronously. Without the
    // notice the click would read as "nothing happened" — the defect this page exists to close.
    [Fact]
    public void Ending_Keeps_The_Row_Drops_The_Action_And_Says_So()
    {
        var linkedActor = Guid.NewGuid();
        var collaborationId = Guid.NewGuid();
        _client.Roster = [new StudioInstructorDto(Guid.NewGuid(), "Linked Teacher", linkedActor)];
        _collaborations.Live = [Collaboration(collaborationId, linkedActor)];

        var cut = RenderPage(_tenantId);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ins-end")));
        cut.Find(".ins-end").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ins-confirm .opt-chip")));
        PickEndReason(cut, "By mutual agreement");
        cut.Find(".ins-confirm-acts button.destructive").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".ins-notice"));
            Assert.Single(cut.FindAll(".ins-card"));
            Assert.Empty(cut.FindAll(".ins-end"));
        });
        Assert.Equal(collaborationId, _collaborations.LastEndedId);
        Assert.Equal("collaboration_end.by_mutual_agreement", _collaborations.LastEndReason);
    }

    // The acting party is built from the viewer's OWN claims — the studio identity only alongside the
    // Host role — so the aggregate, not the page, decides whether this caller may end anything.
    [Fact]
    public void Ending_Acts_As_The_Studio_Not_As_A_Bare_Id()
    {
        var linkedActor = Guid.NewGuid();
        _client.Roster = [new StudioInstructorDto(Guid.NewGuid(), "Linked Teacher", linkedActor)];
        _collaborations.Live = [Collaboration(Guid.NewGuid(), linkedActor)];

        var cut = RenderPage(_tenantId);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ins-end")));
        cut.Find(".ins-end").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ins-confirm .opt-chip")));
        PickEndReason(cut, "Another reason");
        cut.Find(".ins-confirm-acts button.destructive").Click();

        cut.WaitForAssertion(() => Assert.NotNull(_collaborations.LastEndedBy));
        Assert.Equal(_tenantId, _collaborations.LastEndedBy!.Value.TenantId!.Value.Value);
    }

    [Fact]
    public void A_Refused_End_Shows_Why_And_Keeps_The_Dialog_Open()
    {
        var linkedActor = Guid.NewGuid();
        _client.Roster = [new StudioInstructorDto(Guid.NewGuid(), "Linked Teacher", linkedActor)];
        _collaborations.Live = [Collaboration(Guid.NewGuid(), linkedActor)];
        _collaborations.ThrowOnEnd = "studio_collaboration.already_terminal";

        var cut = RenderPage(_tenantId);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ins-end")));
        cut.Find(".ins-end").Click();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ins-confirm .opt-chip")));
        PickEndReason(cut, "Another reason");
        cut.Find(".ins-confirm-acts button.destructive").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.FindAll(".ins-error"));
            // The pending row survives, so the studio can retry without re-opening the dialog.
            Assert.NotEmpty(cut.FindAll(".ins-confirm h3"));
            Assert.Empty(cut.FindAll(".ins-notice"));
        });
    }

    // This folder's default policy is the WIDER PractitionerOrHost (#4376), and a studio's own Teacher
    // carries the tenant claim without the Host role — so they render this roster. The aggregate would
    // refuse their end (they are neither party to a COLLEAGUE's collaboration), and a key that would be
    // refused must not be offered (#2520).
    [Fact]
    public void A_Teacher_Without_The_Host_Role_Is_Offered_No_End_Affordance()
    {
        var linkedActor = Guid.NewGuid();
        _client.Roster = [new StudioInstructorDto(Guid.NewGuid(), "Linked Colleague", linkedActor)];
        _collaborations.Live = [Collaboration(Guid.NewGuid(), linkedActor)];

        var cut = RenderPage(_tenantId, FlowOSRoles.Teacher);

        // The positive half: the roster itself rendered, so the absence below is about the affordance.
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".ins-name")));
        Assert.Empty(cut.FindAll(".ins-end"));
    }

    // #6312 — the owner-picked term is «Поручитися» / "Vouch for"; «Порука»/"Poruka" read as mutual
    // cover-up or loan-guarantor vocabulary to a Ukrainian reader and must not reach this dialog.
    [Fact]
    public void Vouch_Confirm_Uses_The_New_Term_Not_The_Old_Word()
    {
        var linkedActor = Guid.NewGuid();
        _client.Roster = [new StudioInstructorDto(Guid.NewGuid(), "Linked Teacher", linkedActor)];
        _collaborations.Live = [Collaboration(Guid.NewGuid(), linkedActor)];

        var cut = RenderPage(_tenantId);
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ins-poruka")));
        cut.Find(".ins-poruka").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".ins-confirm h3")));
        var dialogText = cut.FindAll(".ins-confirm")
            .Select(d => d.TextContent)
            .Single(t => !string.IsNullOrWhiteSpace(t));

        Assert.Contains("Vouch for", dialogText);
        Assert.DoesNotContain("Порук", dialogText);
        Assert.DoesNotContain("Poruka", dialogText);
    }

    private static CollaborationDto Collaboration(Guid id, Guid actorId) =>
        new(id, Guid.NewGuid(), actorId, Guid.NewGuid(), nameof(CollaborationStatus.Active), false);

    // 4 reasons always resolves OptionPicker to Inline (2..InlineLimit), so the end-confirm dialog
    // always renders `.opt-chip` buttons — never Static or Sheet.
    private static void PickEndReason(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut, string reasonLabel) =>
        cut.FindAll(".ins-confirm .opt-chip").First(c => c.TextContent.Trim() == reasonLabel).Click();

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(Guid tenantId, string role = FlowOSRoles.Host)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, role),
            new Claim(ClaimTypes.Role, role),
            new Claim("tenant_id", tenantId.ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<InstructorsPage>());
    }

    private sealed class FakeCollaborationClient : ICollaborationClient
    {
        public IReadOnlyList<CollaborationDto> Live { get; set; } = [];
        public bool ThrowOnList { get; set; }
        public string? ThrowOnEnd { get; set; }
        public Guid? LastEndedId { get; private set; }
        public string? LastEndReason { get; private set; }
        public CollaborationParty? LastEndedBy { get; private set; }

        public Task<IReadOnlyList<CollaborationDto>> GetPendingRequestsByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);

        public Task<IReadOnlyList<CollaborationDto>> GetLiveCollaborationsByTenantAsync(TenantId tenantId, CancellationToken cancellationToken)
        {
            if (ThrowOnList)
                throw new InvalidOperationException("A second operation was started on this context instance");
            return Task.FromResult(Live);
        }

        public Task<CollaborationDto> EndAsync(CollaborationId id, string reasonCode, CollaborationParty endedBy, CancellationToken cancellationToken)
        {
            if (ThrowOnEnd is { } code)
                throw new InvalidOperationException(code);

            LastEndedId = id.Value;
            LastEndReason = reasonCode;
            LastEndedBy = endedBy;
            return Task.FromResult(Live.First(c => c.Id == id.Value));
        }

        public Task<IReadOnlyList<CollaborationDto>> GetOwnCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);
        public Task<IReadOnlyList<CollaborationDto>> GetActiveCollaborationsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<CollaborationDto>>([]);
        public Task<bool> IsIndependentAsync(PlatformActorId actorId, CancellationToken cancellationToken) => Task.FromResult(true);
        public Task<CollaborationDto> InviteAsync(TenantId tenantId, PlatformActorId actorId, PractitionerProfileId profileId, CollaborationParty invitedBy, CancellationToken cancellationToken, Guid? targetStudioInstructorId = null)
            => throw new NotSupportedException();
        public Task<CollaborationDto> AcceptAsync(CollaborationId id, CollaborationParty acceptedBy, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<CollaborationDto> DeclineAsync(CollaborationId id, CollaborationParty declinedBy, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<CollaborationDto> WithdrawAsync(CollaborationId id, CollaborationParty withdrawnBy, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<CollaborationDto> PauseAsync(CollaborationId id, CollaborationParty pausedBy, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<CollaborationDto> ResumeAsync(CollaborationId id, CollaborationParty resumedBy, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<CollaborationDto> GrantPorukaAsync(CollaborationId id, bool isEmergingTalent, CollaborationParty grantedBy, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    private sealed class FakeStudioInstructorClient : IStudioInstructorClient
    {
        public IReadOnlyList<StudioInstructorDto> Roster { get; set; } = [];
        public bool ThrowOnList { get; set; }
        public bool ThrowOnDelete { get; set; }
        public TenantId LastListTenantId { get; private set; }
        public Guid? LastDeletedInstructorId { get; private set; }

        public Task<StudioInstructorDto> CreateAsync(TenantId tenantId, string displayName, string? avatarUrl, CancellationToken cancellationToken)
            => Task.FromResult(new StudioInstructorDto(Guid.NewGuid(), displayName, null, avatarUrl));

        public Task<IReadOnlyList<FlowOS.Modules.Scheduling.Application.Queries.StudioLeaderDto>> GetLeadersAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<StudioInstructorDto> CreateWithPhoneAsync(TenantId tenantId, string displayName, string? phone, CancellationToken ct) => throw new NotSupportedException();
        public Task UpdateAsync(TenantId tenantId, Guid instructorId, string displayName, string? phone, CancellationToken ct) => throw new NotSupportedException();
        public Task SetShowOnPublicPageAsync(TenantId tenantId, Guid instructorId, bool show, CancellationToken ct) => throw new NotSupportedException();
        public Task ArchiveAsync(TenantId tenantId, Guid instructorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> ReplaceFutureClassesAsync(TenantId tenantId, Guid fromInstructorId, Guid toInstructorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructorDto>> GetInstructorsAsync(TenantId tenantId, CancellationToken cancellationToken)
        {
            LastListTenantId = tenantId;
            if (ThrowOnList)
                throw new InvalidOperationException("A second operation was started on this context instance");
            return Task.FromResult(Roster);
        }

        public Task<string> UploadInstructorAvatarAsync(Guid tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
            => Task.FromResult("/media/fake-avatar");

        public Task DeleteAsync(TenantId tenantId, Guid instructorId, CancellationToken cancellationToken)
        {
            if (ThrowOnDelete)
                throw new InvalidOperationException("scheduling.instructor_delete_referenced");
            LastDeletedInstructorId = instructorId;
            return Task.CompletedTask;
        }
    }
}
