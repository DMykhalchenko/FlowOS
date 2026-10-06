// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.Web.Components.Pages.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #6958 — /practitioner/profile/edit is gallery-only now: «Основне» and «Соцмережі» moved to settings'
// «Профіль». Every non-gallery ?active= (the retired main/bio/social ids, or a bare URL whose old
// default was «main») must redirect to /settings?active=profile so old deep-links and the former
// EditHref keep working — the page's own OnInitialized redirect, not a SettingsDeepLinks route-map entry.
public sealed class EditProfilePageTests : FlowOSTestContext
{
    [Theory]
    [InlineData("bio")]
    [InlineData("main")]
    [InlineData("social")]
    [InlineData(null)]
    public void NonGalleryActive_RedirectsToSettingsProfile(string? active)
    {
        // bUnit binds [SupplyParameterFromQuery] from the NavigationManager's URI, so set it by navigating
        // rather than as a component parameter.
        var nav = Services.GetRequiredService<NavigationManager>();
        nav.NavigateTo(active is null ? "/practitioner/profile/edit" : $"/practitioner/profile/edit?active={active}");

        var cut = Render<EditProfilePage>();

        Assert.EndsWith("/settings?active=profile", nav.Uri);
        // The gallery body must NOT mount on the way out.
        Assert.Empty(cut.FindAll(".pge-surface"));
    }
}
