// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// DEC-229 item 1 — the advisory «вільна ✓» of step 2 of the premises wizard.
public sealed class IsStudioSlugAvailableHandlerTests
{
    private static (FakeTenantRepository Repo, Tenant Tenant) NewStudio()
    {
        var tenant = Tenant.Create(TenantId.New(), "Studio A", "studio-a");
        var repo = new FakeTenantRepository();
        repo.Add(tenant);
        return (repo, tenant);
    }

    [Fact]
    public async Task FreeSlug_IsAvailable()
    {
        var (repo, _) = NewStudio();

        var available = await new IsStudioSlugAvailableHandler(repo).HandleAsync(
            new IsStudioSlugAvailableQuery("studio-new", TenantId.New()), CancellationToken.None);

        Assert.True(available);
    }

    [Fact]
    public async Task SlugOfAnotherStudio_IsTaken()
    {
        var (repo, _) = NewStudio();

        var available = await new IsStudioSlugAvailableHandler(repo).HandleAsync(
            new IsStudioSlugAvailableQuery("studio-a", TenantId.New()), CancellationToken.None);

        Assert.False(available);
    }

    [Fact]
    public async Task OwnCurrentSlug_IsAvailable()
    {
        var (repo, tenant) = NewStudio();

        var available = await new IsStudioSlugAvailableHandler(repo).HandleAsync(
            new IsStudioSlugAvailableQuery("studio-a", tenant.Id), CancellationToken.None);

        Assert.True(available);
    }

    [Fact]
    public async Task CaseAndPadding_AreNormalisedLikeTheWrite()
    {
        var (repo, _) = NewStudio();

        var available = await new IsStudioSlugAvailableHandler(repo).HandleAsync(
            new IsStudioSlugAvailableQuery("  Studio-A ", TenantId.New()), CancellationToken.None);

        Assert.False(available);
    }

    [Fact]
    public async Task BlankSlug_IsAShapeErrorNotTaken()
    {
        var (repo, _) = NewStudio();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => new IsStudioSlugAvailableHandler(repo).HandleAsync(
            new IsStudioSlugAvailableQuery("  ", TenantId.New()), CancellationToken.None));

        Assert.Equal("tenant.slug_required", error.Message);
    }
}
