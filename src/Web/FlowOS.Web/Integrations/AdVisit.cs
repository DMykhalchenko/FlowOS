// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.WebUtilities;

namespace FlowOS.Web.Integrations;

/// <summary>
/// The click of a Meta ad that opened this page, held in the memory of the open page and nowhere else until a form is sent (DEC-456, #13976).
/// A page loaded anew is a new visit without it. Empty while prerendering: there is no circuit yet.
/// </summary>
public sealed class AdVisit
{
    public string? ClickId { get; private set; }

    public AdPage? Landing { get; private set; }

    public void Capture(string address, string? country)
    {
        if (!AdCountry.IsCounted(country) || !Uri.TryCreate(address, UriKind.Absolute, out var uri))
            return;

        var click = QueryHelpers.ParseQuery(uri.Query).TryGetValue("fbclid", out var values) ? values.FirstOrDefault() : null;
        if (!MetaClickMark.IsClickId(click) || LandingOf(uri) is not { } landing)
            return;

        ClickId = click;
        Landing = landing;
    }

    internal static AdPage? LandingOf(Uri uri) =>
        uri.AbsolutePath.Split('/', StringSplitOptions.RemoveEmptyEntries).Select(Uri.UnescapeDataString).ToArray() switch
        {
            ["s", _, "book", var slot, ..] when Guid.TryParse(slot, out var id) => new AdPage.Class(id),
            ["s", var slug, ..] => new AdPage.Space(slug),
            ["p", var slug, ..] => new AdPage.Teacher(slug),
            ["events", var slot, ..] when Guid.TryParse(slot, out var id) => new AdPage.Class(id),
            _ => null,
        };
}

public sealed class AdVisitCaptureHandler(NavigationManager navigation, IHttpContextAccessor httpContextAccessor, AdVisit visit) : CircuitHandler
{
    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        visit.Capture(navigation.Uri, AdCountry.Read(httpContextAccessor.HttpContext?.Request));
        return base.OnCircuitOpenedAsync(circuit, cancellationToken);
    }
}
