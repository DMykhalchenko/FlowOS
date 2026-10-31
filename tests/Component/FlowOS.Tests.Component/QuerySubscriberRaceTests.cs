// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Rendering;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #9178 — prod: «Collection was modified» in SupplyParameterFromQueryValueProvider.OnLocationChanged on /p/{slug}?book=. In .NET 10 the provider
// buffers a subscriber that SUBSCRIBES during its walk, but UNSUBSCRIBE removes from the set the walk is enumerating: a [SupplyParameterFromQuery]
// component disposed by the re-render the navigation causes breaks the navigation. bUnit dispatches the notification without observing its exception,
// so these tests read what decides it instead — whether the query reader is gone already INSIDE the navigation turn (the walk), or only after it.
public sealed class QuerySubscriberRaceTests : FlowOSTestContext
{
    private string MarkupRightAfter<T>(IRenderedComponent<T> cut, string uri) where T : IComponent
    {
        var nav = Services.GetRequiredService<NavigationManager>();
        string? markup = null;
        cut.InvokeAsync(() =>
        {
            nav.NavigateTo(uri);
            markup = cut.Markup;
        }).GetAwaiter().GetResult();
        return markup!;
    }

    // The control: a plain conditional drops the reader inside the navigation turn — the disposal that mutates the provider's walk.
    [Fact]
    public void APlainConditional_DropsTheQueryReader_InsideTheNavigation()
    {
        var cut = Render<PlainHost>();
        MarkupRightAfter(cut, "/p/slug?book=1");
        cut.WaitForAssertion(() => Assert.Contains("reader", cut.Markup));

        Assert.DoesNotContain("reader", MarkupRightAfter(cut, "/p/slug"));
    }

    [Fact]
    public void AfterNavigation_DropsTheQueryReader_OnlyAfterTheNavigation()
    {
        var cut = Render<DeferredHost>();
        MarkupRightAfter(cut, "/p/slug?book=1");
        cut.WaitForAssertion(() => Assert.Contains("reader", cut.Markup));

        Assert.Contains("reader", MarkupRightAfter(cut, "/p/slug"));
        cut.WaitForAssertion(() => Assert.DoesNotContain("reader", cut.Markup));
    }

    [Fact]
    public void AfterNavigation_ShowsTheContent_AfterTheNavigationThatAsksForIt()
    {
        var cut = Render<DeferredHost>();

        Assert.DoesNotContain("reader", MarkupRightAfter(cut, "/p/slug?book=1"));
        cut.WaitForAssertion(() => Assert.Contains("reader", cut.Markup));
    }

    private sealed class QueryReader : ComponentBase
    {
        [SupplyParameterFromQuery(Name = "guest")] public string? Guest { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder) => builder.AddContent(0, "reader");
    }

    private sealed class PlainHost : ComponentBase
    {
        [SupplyParameterFromQuery(Name = "book")] public string? Book { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            if (Book is not null)
            {
                builder.OpenComponent<QueryReader>(0);
                builder.CloseComponent();
            }
        }
    }

    private sealed class DeferredHost : ComponentBase
    {
        [SupplyParameterFromQuery(Name = "book")] public string? Book { get; set; }

        protected override void BuildRenderTree(RenderTreeBuilder builder)
        {
            var book = Book;
            builder.OpenComponent<AfterNavigation>(0);
            builder.AddComponentParameter(1, nameof(AfterNavigation.When), book is not null);
            builder.AddComponentParameter(2, nameof(AfterNavigation.ChildContent), (RenderFragment)(inner =>
            {
                if (book is not null)
                {
                    inner.OpenComponent<QueryReader>(0);
                    inner.CloseComponent();
                }
            }));
            builder.CloseComponent();
        }
    }
}
