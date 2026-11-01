using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class CreateStudioInstructorPageTests : FlowOSTestContext
{
    private readonly FakeStudioInstructorClient _client = new();
    private readonly Guid _tenantId = Guid.NewGuid();

    public CreateStudioInstructorPageTests()
    {
        Services.AddSingleton<IStudioInstructorClient>(_client);

        // #3336 — the avatar field is a FlowUpload; the canvas crop is the browser's job and a bUnit
        // DOM has none, so it is stubbed (same pattern as PractitionerProfilePageAvatarUploadTests).
        JSInterop.Setup<bool>("flowosCrop.begin", _ => true).SetResult(true);
        JSInterop.Setup<string>("flowosCrop.apply", _ => true).SetResult("Y3JvcHBlZA==");
    }

    [Fact]
    public void Renders_DisplayName_Field()
    {
        var cut = RenderPage(_tenantId);

        Assert.NotEmpty(cut.FindAll("input[name=instructor-name]"));
    }

    // #4850 — every row this form creates starts unlinked (DEC-032; this form has no consent to spend),
    // so the note is permanent and shown before submit, not conditional like the roster's own note.
    [Fact]
    public void Renders_The_Unlinked_Consequence_Note()
    {
        var cut = RenderPage(_tenantId);

        Assert.NotEmpty(cut.FindAll(".ci-unlinked-note"));
    }

    [Fact]
    public void Renders_Avatar_Upload_Field()
    {
        var cut = RenderPage(_tenantId);

        Assert.NotEmpty(cut.FindAll("input[type=file]"));
    }

    [Fact]
    public void Save_Calls_Create_With_Entered_DisplayName()
    {
        var cut = RenderPage(_tenantId);

        cut.Find("input[name=instructor-name]").Change("Olena Koval");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_client.CreateCalled);
            Assert.Equal(_tenantId, _client.LastTenantId.Value);
            Assert.Equal("Olena Koval", _client.LastDisplayName);
            Assert.Null(_client.LastAvatarUrl);
        });
    }

    // #3336 — the acceptance criterion: an uploaded avatar is cropped, uploaded via
    // IStudioInstructorClient.UploadInstructorAvatarAsync, and the returned /media/{ref} is the value
    // CreateAsync actually persists.
    [Fact]
    public void Save_WithAvatarPicked_UploadsAndCreatesWithReturnedMediaRef()
    {
        var cut = RenderPage(_tenantId);

        cut.Find("input[name=instructor-name]").Change("Petro S.");
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[type=file]")));
        cut.FindComponent<InputFile>().UploadFiles(
            InputFileContent.CreateFromText("the original picked bytes", "avatar.jpg", contentType: "image/jpeg"));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fsh-sheet")));
        cut.Find(".fu-crop-acts .fu-trigger").Click();
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_client.CreateCalled);
            Assert.Equal("/media/fake-avatar", _client.LastAvatarUrl);
        });
    }

    // #4764 — the parent link named «Простори» → /practitioner/venues, which told the user that adding a
    // teacher was a step of editing a room.
    [Fact]
    public void Cancel_LeavesForTheRoster_NotForVenues()
    {
        var dock = Services.GetRequiredService<FlowOS.Web.Components.ShellDockState>();
        RenderPage(_tenantId);

        dock.Current!.OnClose();

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith("/practitioner/instructors", nav.Uri);
    }

    [Fact]
    public void Navigates_To_Instructor_Roster_After_Successful_Create()
    {
        // #3335 — lands on the roster so the just-created instructor is visible (was /practitioner/venues,
        // which lists spaces only, making a successful create look like a no-op).
        var cut = RenderPage(_tenantId);

        cut.Find("input[name=instructor-name]").Change("Ihor T.");
        cut.Find("form").Submit();

        var nav = Services.GetRequiredService<NavigationManager>();
        // #8849 / D52-C8 — it returns to the roster naming the instructor it made, so the roster can highlight it.
        cut.WaitForAssertion(() =>
        {
            var landed = new Uri(nav.Uri);
            Assert.Equal("/practitioner/instructors", landed.AbsolutePath);
            Assert.Contains("created=", landed.Query);
        });
    }

    // #4733 — the handler now refuses a duplicate unlinked placeholder name; this asserts the page shows
    // the localized rejection instead of the generic "Common.UnexpectedError" catch-all (which is what a
    // host would see if this surfaced as anything other than InvalidOperationException with a known code).
    [Fact]
    public void DuplicateNameRejection_ShowsTheLocalizedMessage_NotTheGenericFallback()
    {
        _client.ThrowOnCreate = new InvalidOperationException("scheduling.instructor_duplicate_placeholder_name");
        var cut = RenderPage(_tenantId);

        cut.Find("input[name=instructor-name]").Change("Дар'я");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            var message = cut.Find(".flow-inline-message-error").TextContent;
            Assert.Contains("already on the list", message);
            Assert.DoesNotContain("unexpected error", message);
        });
    }

    [Fact]
    public void Without_Tenant_Shows_Forbidden_And_Does_Not_Create()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "NoTenant"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateStudioInstructorPage>());

        Assert.Empty(cut.FindAll("input[name=instructor-name]"));
        Assert.False(_client.CreateCalled);
    }

    // #6603 — the route's policy is PractitionerOrHost and a studio's own Teacher carries the tenant claim
    // without the Host role, so the tenant alone was enough to type this URL and roster an instructor.
    [Fact]
    public void ATeacherWithTheTenantClaimButNoHostRole_SeesTheForbiddenPanel_AndNoForm()
    {
        var cut = RenderPage(_tenantId, FlowOSRoles.Teacher);

        Assert.NotEmpty(cut.FindAll("[role=alert]"));
        Assert.Empty(cut.FindAll("input[name=instructor-name]"));
        Assert.False(_client.CreateCalled);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(Guid tenantId, string role = FlowOSRoles.Host)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Host"),
            new Claim(ClaimTypes.Role, role),
            new Claim("tenant_id", tenantId.ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateStudioInstructorPage>());
    }

    private sealed class FakeStudioInstructorClient : IStudioInstructorClient
    {
        public bool CreateCalled { get; private set; }
        public TenantId LastTenantId { get; private set; }
        public string LastDisplayName { get; private set; } = string.Empty;
        public string? LastAvatarUrl { get; private set; }
        public InvalidOperationException? ThrowOnCreate { get; set; }

        public Task<StudioInstructorDto> CreateAsync(TenantId tenantId, string displayName, string? avatarUrl, CancellationToken cancellationToken)
        {
            CreateCalled = true;
            LastTenantId = tenantId;
            LastDisplayName = displayName;
            LastAvatarUrl = avatarUrl;
            if (ThrowOnCreate is not null)
                throw ThrowOnCreate;
            return Task.FromResult(new StudioInstructorDto(Guid.NewGuid(), displayName, null, avatarUrl));
        }

        public Task<IReadOnlyList<FlowOS.Modules.Scheduling.Application.Queries.StudioLeaderDto>> GetLeadersAsync(TenantId tenantId, CancellationToken ct) => throw new NotSupportedException();
        public Task<StudioInstructorDto> CreateWithPhoneAsync(TenantId tenantId, string displayName, string? phone, CancellationToken ct) => throw new NotSupportedException();
        public Task UpdateAsync(TenantId tenantId, Guid instructorId, string displayName, string? phone, CancellationToken ct) => throw new NotSupportedException();
        public Task SetShowOnPublicPageAsync(TenantId tenantId, Guid instructorId, bool show, CancellationToken ct) => throw new NotSupportedException();
        public Task ArchiveAsync(TenantId tenantId, Guid instructorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> ReplaceFutureClassesAsync(TenantId tenantId, Guid fromInstructorId, Guid toInstructorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<StudioInstructorDto>> GetInstructorsAsync(TenantId tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudioInstructorDto>>([]);

        public Task<string> UploadInstructorAvatarAsync(Guid tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
            => Task.FromResult("/media/fake-avatar");

        public Task DeleteAsync(TenantId tenantId, Guid instructorId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
