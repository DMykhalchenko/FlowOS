// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Web.Localization;
using Microsoft.AspNetCore.Components.Server.Circuits;
using Microsoft.AspNetCore.Localization;

namespace FlowOS.Web.Embed;

// ADR-0024 §6 — a framed page has no cookies, so its language cannot come from the culture cookie
// every other page uses. It comes from the frame URL's `lang` parameter, and only under /embed.
public static class EmbedCulture
{
    public const string PathPrefix = "/embed";
    public const string LangParameter = "lang";

    public static CultureInfo? Parse(string? lang) =>
        lang is not null && SupportedCultures.Codes.Contains(lang, StringComparer.Ordinal)
            ? CultureInfo.GetCultureInfo(lang)
            : null;
}

// The HTTP half: the prerendered document. First in the provider chain, and silent everywhere but /embed.
public sealed class EmbedRequestCultureProvider : RequestCultureProvider
{
    public override Task<ProviderCultureResult?> DetermineProviderCultureResult(HttpContext httpContext)
    {
        if (httpContext.Request.Path.StartsWithSegments(EmbedCulture.PathPrefix, StringComparison.OrdinalIgnoreCase)
            && EmbedCulture.Parse(httpContext.Request.Query[EmbedCulture.LangParameter]) is { } culture)
            return Task.FromResult<ProviderCultureResult?>(new ProviderCultureResult(culture.Name));

        return NullProviderCultureResult;
    }
}

// The circuit half. The interactive circuit's own connection request carries neither the cookie nor the
// frame's query string, so every inbound activity would otherwise run in the default culture and the
// page would flip language the moment it became interactive. The page records its culture here once;
// the handler below re-applies it around each activity.
public sealed class EmbedCircuitCulture
{
    public CultureInfo? Culture { get; private set; }

    public void Use(CultureInfo culture)
    {
        Culture = culture;
        Apply();
    }

    public void Apply()
    {
        if (Culture is null) return;
        CultureInfo.CurrentCulture = Culture;
        CultureInfo.CurrentUICulture = Culture;
    }
}

public sealed class EmbedCultureCircuitHandler(EmbedCircuitCulture culture) : CircuitHandler
{
    public override Func<CircuitInboundActivityContext, Task> CreateInboundActivityHandler(
        Func<CircuitInboundActivityContext, Task> next) =>
        context =>
        {
            culture.Apply();
            return next(context);
        };
}
