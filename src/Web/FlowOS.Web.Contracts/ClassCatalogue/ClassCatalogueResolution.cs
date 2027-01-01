// SPDX-License-Identifier: Apache-2.0
using System.Text.Json.Serialization;

namespace FlowOS.Web.ClassCatalogue;

/// <summary>What the catalogue says about one page: how many classes and teachers it holds and the state that follows (§4.3).</summary>
public sealed record ClassCatalogueResolution(ClassCatalogueTarget Target, ClassCataloguePageState State, int Classes, int Teachers)
{
    /// <summary>The page's own path, which is also its canonical.</summary>
    [JsonIgnore]
    public string CanonicalPath => Target.Path;

    /// <summary>Only an Indexable page is in the sitemap; a Thin one answers but is in no sitemap and no <c>llms.txt</c>.</summary>
    [JsonIgnore]
    public bool InSitemap => State == ClassCataloguePageState.Indexable;

    /// <summary>The robots directive the page carries: Thin says <c>noindex, follow</c> (its links still lead somewhere), Indexable and Absent say nothing.</summary>
    [JsonIgnore]
    public string? RobotsDirective => State == ClassCataloguePageState.Thin ? "noindex, follow" : null;
}
