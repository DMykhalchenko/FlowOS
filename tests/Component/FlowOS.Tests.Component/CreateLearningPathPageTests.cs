using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Pages.Admin.LearningPaths;
using FlowOS.Web.ContentHub;
using FlowOS.Web.LearningPaths;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class CreateLearningPathPageTests : FlowOSTestContext
{
    private readonly FakeLearningPathClient _learningPathClient = new();
    private readonly FakeContentAdminClientForPicker _contentClient = new();

    public CreateLearningPathPageTests()
    {
        Services.AddSingleton<ILearningPathClient>(_learningPathClient);
        Services.AddSingleton<IContentAdminClient>(_contentClient);
    }

    [Fact]
    public void Should_Show_Validation_Error_When_Title_Missing_On_Submit()
    {
        var cut = RenderPage();

        cut.Find("form").Submit();

        Assert.Contains("Title is required", cut.Markup);
    }

    // #6198 — Slug has no input of its own; it is derived from Title on every keystroke (DeriveSlug).
    // A punctuation-only title derives to nothing via the transliterate-then-strip regex, and
    // LearningPathSlugs.Derive falls back to a short random slug rather than leaving [Required] to
    // block the submit with no field left to show a ValidationMessage next to.
    [Fact]
    public void Should_Fall_Back_To_A_Generated_Slug_When_Title_Derives_To_Nothing()
    {
        var cut = RenderPage();

        cut.Find("input[name=lp-title]").Change("!!!");
        cut.Find("form").Submit();

        Assert.True(_learningPathClient.Created);
        Assert.StartsWith("path-", _learningPathClient.LastCreatedSlug);
    }

    [Fact]
    public void Should_Create_And_Navigate_To_Edit_Route_On_Save()
    {
        var cut = RenderPage();

        cut.Find("input[name=lp-title]").Change("Yoga for beginners");
        cut.Find("form").Submit();

        Assert.True(_learningPathClient.Created);
        Assert.Equal("yoga-for-beginners", _learningPathClient.LastCreatedSlug);
        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.Contains($"/admin/learning-paths/{_learningPathClient.LastCreatedId}", nav.Uri);
    }

    [Fact]
    public void Should_Add_Step_Locally_And_Persist_It_On_Save()
    {
        var cut = RenderPage();

        cut.Find("input[name=lp-title]").Change("Yoga for beginners");
        cut.Find("button:contains('Add step')").Click();
        cut.Find("input[name=lpe-step-title-0]").Change("Intro class");
        cut.Find("form").Submit();

        Assert.True(_learningPathClient.Created);
        Assert.Single(_learningPathClient.AddedSteps);
        Assert.Equal("Intro class", _learningPathClient.AddedSteps[0].Title);
    }

    [Fact]
    public void Should_Preserve_Inputs_When_Api_Returns_Error()
    {
        _learningPathClient.ThrowOnCreate = true;
        var cut = RenderPage();

        cut.Find("input[name=lp-title]").Change("Yoga for beginners");
        cut.Find("form").Submit();

        Assert.Equal("Yoga for beginners", cut.Find("input[name=lp-title]").GetAttribute("value"));
        Assert.Contains("unexpected error", cut.Markup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Should_Show_Forbidden_When_No_Tenant()
    {
        var cut = RenderPage(includeTenant: false);

        Assert.Contains("Access unavailable", cut.Markup);
    }

    [Fact]
    public void Should_Show_Preset_Picker_When_Zero_Steps_In_Create_Mode()
    {
        var cut = RenderPage();

        Assert.NotEmpty(cut.FindAll("button.lpe-preset"));
        Assert.Contains("Welcome series", cut.Markup);
    }

    [Fact]
    public void Should_Hide_Preset_Picker_Once_A_Step_Exists()
    {
        var cut = RenderPage();

        cut.Find("button:contains('Add step')").Click();

        Assert.Empty(cut.FindAll("button.lpe-preset"));
    }

    [Fact]
    public void Should_Hide_Preset_Picker_In_Edit_Mode_Even_With_Zero_Steps()
    {
        var pathId = Guid.NewGuid();
        _learningPathClient.SeedForEdit(pathId, []);

        var cut = RenderEditPage(pathId);

        Assert.Empty(cut.FindAll("button.lpe-preset"));
    }

    // #6198 — the field has no input in create mode (the tests above), but the URL a published path
    // already lives at is real information, so it still shows — read-only — once Id is set.
    [Fact]
    public void Should_Show_Slug_ReadOnly_In_Edit_Mode()
    {
        var pathId = Guid.NewGuid();
        _learningPathClient.SeedForEdit(pathId, []);

        var cut = RenderEditPage(pathId);

        var slugInput = cut.Find("input[name=lp-slug]");
        Assert.Equal("yoga-for-beginners", slugInput.GetAttribute("value"));
        Assert.True(slugInput.HasAttribute("disabled"));
    }

    // #6198 — the whole point: nothing to type a slug into before there is a title to derive one from.
    [Fact]
    public void Should_Not_Show_Slug_Field_In_Create_Mode()
    {
        var cut = RenderPage();

        Assert.Empty(cut.FindAll("input[name=lp-slug]"));
    }

    [Fact]
    public void Should_Create_Path_And_Add_Preset_Steps_On_Preset_Selection()
    {
        var cut = RenderPage();

        cut.Find("input[name=lp-title]").Change("Yoga for beginners");
        cut.Find("button:contains('Onboarding + assessment')").Click();

        Assert.True(_learningPathClient.Created);
        Assert.Equal(4, _learningPathClient.AddedSteps.Count);
        Assert.Equal(
            ["Introductory material", "Practice", "Final assessment", "Additional materials"],
            _learningPathClient.AddedSteps.Select(s => s.Title));
        Assert.Equal(
            [true, true, true, false],
            _learningPathClient.AddedSteps.Select(s => s.IsRequired));

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.Contains($"/admin/learning-paths/{_learningPathClient.LastCreatedId}", nav.Uri);
    }

    [Fact]
    public void Should_Not_Fire_Preset_When_Title_Missing()
    {
        var cut = RenderPage();

        cut.Find("button:contains('Single module')").Click();

        Assert.False(_learningPathClient.Created);
        Assert.Contains("Title is required", cut.Markup);
    }

    [Fact]
    public void Should_Remove_Step_Via_Save_In_Edit_Mode()
    {
        var pathId = Guid.NewGuid();
        var keptStep = new PathStepDto(Guid.NewGuid(), 1, "Keep this", null, null, false);
        var removedStep = new PathStepDto(Guid.NewGuid(), 2, "Remove this", null, null, false);
        _learningPathClient.SeedForEdit(pathId, [keptStep, removedStep]);

        var cut = RenderEditPage(pathId);

        // The second step row's remove (✕) button — rows render in order, so its selector is the last one.
        cut.FindAll(".lpe-step button.flow-button-destructive")[^1].Click();
        cut.Find("form").Submit();

        Assert.Contains(removedStep.Id, _learningPathClient.RemovedStepIds);
        Assert.DoesNotContain(keptStep.Id, _learningPathClient.RemovedStepIds);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderEditPage(Guid id)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, "Admin"),
            new(ClaimTypes.Role, FlowOSRoles.Host),
            new("tenant_id", Guid.NewGuid().ToString()),
        };
        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateLearningPathPage>(p => p.Add(x => x.Id, id)));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(bool includeTenant = true)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.Name, "Admin"),
            new(ClaimTypes.Role, FlowOSRoles.Host)
        };
        if (includeTenant)
            claims.Add(new Claim("tenant_id", Guid.NewGuid().ToString()));

        var user = new ClaimsPrincipal(new ClaimsIdentity(claims, "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateLearningPathPage>());
    }

    // Only what the picker reads (published pages); every write throws — this page never calls them.
    private sealed class FakeContentAdminClientForPicker : IContentAdminClient
    {
        public Task<IReadOnlyList<ContentPageListItemDto>> GetAllPagesAsync(TenantId tenantId, CancellationToken ct)
            => Task.FromResult<IReadOnlyList<ContentPageListItemDto>>([]);

        public Task<PagedResult<ContentPageListItemDto>> GetPagesAsync(
            TenantId tenantId, ContentPageStatus? status, int page, int pageSize, CancellationToken cancellationToken)
            => Task.FromResult(new PagedResult<ContentPageListItemDto>([], 0, page, pageSize));

        public Task<ContentPageDto?> GetPageAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ContentPageDto> CreatePageAsync(TenantId tenantId, string slug, string title, string body, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ContentPageDto> CreatePageWithBlocksAsync(TenantId tenantId, string slug, string title, IReadOnlyList<ContentBlockRequest> blocks, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ContentPageDto> UpdatePageAsync(TenantId tenantId, Guid id, string title, string body, string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ContentPageDto> UpdatePageWithBlocksAsync(TenantId tenantId, Guid id, string title, IReadOnlyList<ContentBlockRequest> blocks, string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<string> UploadOgImageAsync(TenantId tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ContentPageDto> ChangeSlugAsync(TenantId tenantId, Guid id, string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ContentPageDto> PublishAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ContentPageDto> UnpublishAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<ContentPageDto> ArchiveAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }

    private sealed class FakeLearningPathClient : ILearningPathClient
    {
        public bool ThrowOnCreate { get; set; }
        public bool Created { get; private set; }
        public Guid LastCreatedId { get; private set; }
        public string? LastCreatedSlug { get; private set; }
        public List<(string Title, Guid? ContentPageId, Guid? ClassTypeId, bool IsRequired)> AddedSteps { get; } = [];
        public List<Guid> RemovedStepIds { get; } = [];
        public List<IReadOnlyList<Guid>> ReorderCalls { get; } = [];

        // Edit-mode seed: GetAsync returns this for a matching id, and every mutation below reads/writes it.
        public Guid? SeededPathId { get; set; }
        private List<PathStepDto> _steps = [];

        public void SeedForEdit(Guid pathId, IReadOnlyList<PathStepDto> steps)
        {
            SeededPathId = pathId;
            _steps = [.. steps];
        }

        public Task<PublishedLearningPathDto?> GetPublishedAsync(TenantId tenantId, string slug, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<PagedResult<LearningPathListItemDto>> GetTenantPathsAsync(
            TenantId tenantId, LearningPathStatus? statusFilter, PageRequest page, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<LearningPathEnrollmentView>> GetEnrollmentsForPathAsync(
            TenantId tenantId, Guid learningPathId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<LearningPathDetailDto?> GetAsync(TenantId tenantId, Guid id, CancellationToken cancellationToken)
        {
            if (SeededPathId != id) return Task.FromResult<LearningPathDetailDto?>(null);
            return Task.FromResult<LearningPathDetailDto?>(new LearningPathDetailDto(
                id, "yoga-for-beginners", "Yoga for beginners", "Draft",
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, _steps));
        }

        public Task<LearningPathDetailDto> CreateAsync(TenantId tenantId, string slug, string title, CancellationToken cancellationToken)
        {
            if (ThrowOnCreate) throw new InvalidOperationException("Unexpected error occurred.");
            Created = true;
            LastCreatedId = Guid.NewGuid();
            LastCreatedSlug = slug;
            return Task.FromResult(new LearningPathDetailDto(
                LastCreatedId, slug, title, "Draft", DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, _steps));
        }

        public Task<LearningPathDetailDto> AddStepAsync(
            TenantId tenantId, Guid pathId, string title, Guid? contentPageId, Guid? classTypeId, bool isRequired,
            CancellationToken cancellationToken)
        {
            AddedSteps.Add((title, contentPageId, classTypeId, isRequired));
            _steps.Add(new PathStepDto(Guid.NewGuid(), _steps.Count + 1, title, contentPageId, classTypeId, isRequired));
            return Task.FromResult(new LearningPathDetailDto(
                pathId, "yoga-for-beginners", "Yoga for beginners", "Draft",
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, _steps));
        }

        public Task<LearningPathDetailDto> RemoveStepAsync(TenantId tenantId, Guid pathId, Guid stepId, CancellationToken cancellationToken)
        {
            RemovedStepIds.Add(stepId);
            _steps = [.. _steps.Where(s => s.Id != stepId)];
            return Task.FromResult(new LearningPathDetailDto(
                pathId, "yoga-for-beginners", "Yoga for beginners", "Draft",
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, _steps));
        }

        public Task<LearningPathDetailDto> ReorderStepsAsync(
            TenantId tenantId, Guid pathId, IReadOnlyList<Guid> orderedStepIds, CancellationToken cancellationToken)
        {
            ReorderCalls.Add(orderedStepIds);
            _steps = [.. orderedStepIds.Select((id, i) => _steps.First(s => s.Id == id) with { Order = i + 1 })];
            return Task.FromResult(new LearningPathDetailDto(
                pathId, "yoga-for-beginners", "Yoga for beginners", "Draft",
                DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null, _steps));
        }

        public Task<LearningPathDetailDto> PublishAsync(TenantId tenantId, Guid pathId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<LearningPathDetailDto> UnpublishAsync(TenantId tenantId, Guid pathId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<LearningPathDetailDto> ArchiveAsync(TenantId tenantId, Guid pathId, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        // #5246 — EnrollmentDetail's read-only step list; not exercised by this editor-focused fake.
        public Task<IReadOnlyList<PublishedStepDto>?> GetStepsAsync(TenantId tenantId, Guid learningPathId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
    }
}
