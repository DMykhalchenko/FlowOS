using FlowOS.Web.Components.Pages.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #2324 — /practitioner/media-library folds into the Profile §4a edit-form drum as a new «Галерея»
// category (ProfileGalleryEditBody), mirroring the #1890/#2323 redirect-stub precedent. This route
// survives only as a deep-link fallback into the edit-form drum.
public sealed class MediaLibraryPageTests : FlowOSTestContext
{
    [Fact]
    public void MediaLibraryPage_RedirectsToProfileEditGalleryCategory()
    {
        var cut = Render<MediaLibraryPage>();

        var nav = Services.GetRequiredService<NavigationManager>();
        Assert.EndsWith("/practitioner/profile/edit?active=gallery", nav.Uri);
    }
}
