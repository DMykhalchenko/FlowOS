// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.SEO;

/// <summary>
/// One advertised URL: a site-root-relative path plus the two hints the sitemap protocol carries.
/// </summary>
/// <remarks>
/// <para>
/// The generator took two lists of slugs before #3726 and built the paths itself, which is why it could
/// only ever emit the two URL shapes that were written into it — the storefront and every Content Hub
/// page were unreachable by construction, not by oversight. Deciding WHAT is public is now the caller's
/// job (it is the only layer that can ask), and the generator's job is to render a decided list.
/// </para>
/// <para>
/// The path is relative so that the base URL is applied in exactly one place; a caller that passes an
/// absolute URL would get it silently concatenated onto the base.
/// </para>
/// </remarks>
internal sealed record SitemapEntry(string Path, string ChangeFrequency, string Priority);
