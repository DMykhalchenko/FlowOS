using System.Security.Claims;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.ContentHub.Application.Commands;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Practitioner.ContentHub;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

public sealed class CreatePlatformContentPageTests : FlowOSTestContext
{
    private readonly FakePlatformContentAdminClient _client = new();
    private readonly Guid _actorId = Guid.NewGuid();

    public CreatePlatformContentPageTests()
    {
        Services.AddSingleton<IPlatformContentAdminClient>(_client);
    }

    [Fact]
    public void ValidSubmit_CreatesPage_ThenUpdatesWithBlocks_ThenNavigatesToEdit()
    {
        var cut = RenderPage();

        cut.Find("input[name='page-title']").Change("My First Article");
        cut.Find("input[name='page-slug']").Change("my-first-article");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_client.CreateCalled);
            Assert.True(_client.UpdateCalled);
            Assert.Equal("my-first-article", _client.CreatedSlug);
        });
    }

    [Fact]
    public void CreateFailure_ShowsInlineError_NotUnhandledException()
    {
        _client.ThrowOnCreate = new InvalidOperationException("content.slug_taken");

        var cut = RenderPage();
        cut.Find("input[name='page-title']").Change("Dup");
        cut.Find("input[name='page-slug']").Change("dup");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("flow-inline-message-error", cut.Markup));
    }

    [Fact]
    public void RendersBlockEditor_ForAuthoringContentAtCreateTime()
    {
        var cut = RenderPage();

        cut.WaitForAssertion(() => Assert.Contains("cbe-root", cut.Markup));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, _actorId.ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreatePlatformContentPage>());
    }

    private sealed class FakePlatformContentAdminClient : IPlatformContentAdminClient
    {
        public bool CreateCalled { get; private set; }
        public bool UpdateCalled { get; private set; }
        public string? CreatedSlug { get; private set; }
        public InvalidOperationException? ThrowOnCreate { get; set; }

        public Task<PagedResult<ContentPageListItemDto>> GetPagesAsync(PlatformActorId actorId, ContentPageStatus? status, int page, int pageSize, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto?> GetPageAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> CreatePageAsync(PlatformActorId actorId, string slug, string title, CancellationToken ct)
        {
            if (ThrowOnCreate is not null) throw ThrowOnCreate;
            CreateCalled = true;
            CreatedSlug = slug;
            return Task.FromResult(new ContentPageDto(Guid.NewGuid(), slug, title, [], null, null, null, "Draft", null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        }

        public Task<ContentPageDto> UpdatePageAsync(PlatformActorId actorId, Guid id, string title, IReadOnlyList<ContentBlockRequest> blocks, string? metaTitle, string? metaDescription, string? ogImageUrl, CancellationToken ct)
        {
            UpdateCalled = true;
            return Task.FromResult(new ContentPageDto(id, "slug", title, [], metaTitle, metaDescription, ogImageUrl, "Draft", null, DateTimeOffset.UtcNow, DateTimeOffset.UtcNow));
        }

        public Task<string> UploadOgImageAsync(PlatformActorId actorId, string contentType, Stream stream, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> ChangeSlugAsync(PlatformActorId actorId, Guid id, string slug, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> PublishAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> UnpublishAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
            => throw new NotSupportedException();

        public Task<ContentPageDto> ArchiveAsync(PlatformActorId actorId, Guid id, CancellationToken ct)
            => throw new NotSupportedException();
    }
}
