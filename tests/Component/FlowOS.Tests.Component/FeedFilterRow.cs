// SPDX-License-Identifier: Apache-2.0
using Bunit;
using Microsoft.AspNetCore.Components;

namespace FlowOS.Tests.Component;

// S2b (#8171): the period scope and the sub-view axis left the plate where the filter stands in, so a test that drives them drives the filter's row (the 768+ part of FlowFilter,
// which is always in the markup — the stylesheet shows one part). A pill is found by its category id, never by its localized words. Every read or click is ONE dispatch on the
// renderer's own context, so no render can land between the find and the click (#6355).
internal static class FeedFilterRow
{
    private static string Pill(string id) => $".ff-row .ff-pill[data-category='{id}']";

    public static bool Offers<T>(this IRenderedComponent<T> cut, string id) where T : IComponent => cut.FindAll(Pill(id)).Count > 0;

    /// <summary>The labels of a single-choice category (a segment of up to three options, chips beyond that)'s options («period»: Сьогодні · Тиждень · Усе; «view»: the cell's sub-views); empty when the cell does not offer it.</summary>
    public static string[] Options<T>(this IRenderedComponent<T> cut, string id) where T : IComponent
    {
        string[] options = [];
        cut.InvokeAsync(() => options = Open(cut, id, items => items.Select(i => i.TextContent.Trim()).ToArray())).GetAwaiter().GetResult();
        return options;
    }

    /// <summary>The index of the option that is chosen, -1 when the cell does not offer the category.</summary>
    public static int ActiveIndex<T>(this IRenderedComponent<T> cut, string id) where T : IComponent
    {
        var index = -1;
        cut.InvokeAsync(() => index = Open(cut, id, items => items.ToList().FindIndex(i => i.GetAttribute("aria-checked") == "true"))).GetAwaiter().GetResult();
        return index;
    }

    /// <summary>Chooses the option at <paramref name="index"/> of a single-choice category.</summary>
    public static async Task PickAsync<T>(this IRenderedComponent<T> cut, string id, int index) where T : IComponent
    {
        await cut.InvokeAsync(() => cut.Find(Pill(id)).Click());
        await cut.InvokeAsync(() => cut.FindAll(".ff-pop [aria-checked]")[index].Click());
    }

    private static TResult Open<T, TResult>(IRenderedComponent<T> cut, string id, Func<IReadOnlyList<AngleSharp.Dom.IElement>, TResult> use) where T : IComponent
    {
        if (!cut.Offers(id))
            return use([]);
        cut.Find(Pill(id)).Click();
        var result = use(cut.FindAll(".ff-pop [aria-checked]").ToList());
        if (cut.FindAll(".ff-pop").Count > 0)
            cut.Find(Pill(id)).Click();
        return result;
    }
}
