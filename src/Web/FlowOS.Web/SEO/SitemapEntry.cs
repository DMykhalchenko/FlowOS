// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.SEO;

/// <summary>
/// One advertised URL: a site-root-relative path, and the time its content actually changed when we
/// know it.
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
/// <para>
/// <b><c>LastModified</c> is nullable on purpose, and null is the honest answer for most of the
/// page set (#5635).</b> A <c>lastmod</c> equal to the time the document was GENERATED is worse than
/// none: it tells a crawler every URL changed on every fetch, which trains it to ignore the field on
/// this site — so the value is emitted only where the content itself carries a modification time (a
/// content page's <c>UpdatedAt</c>, a legal document's effective date) and omitted everywhere else.
/// A page whose copy lives in the binary has no such time: a deploy is not a content change, and the
/// assembly timestamp moves on every release whether or not the page did.
/// </para>
/// <para>
/// <b><c>changefreq</c> and <c>priority</c> were removed here, not forgotten.</b> They were the only
/// two fields this record carried, and they are the two the sitemap protocol defines as hints that
/// Google states outright it ignores. Keeping them cost something real: every new URL had to be
/// assigned two values that change nothing, which is attention spent on a field that does not matter
/// — beside a field that does. Reversible in one commit if a crawler is ever shown to use them.
/// </para>
/// </remarks>
internal sealed record SitemapEntry(string Path, DateTimeOffset? LastModified);
