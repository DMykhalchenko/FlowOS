// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Localization;

/// <summary>
/// Anchor type for the public-area, page-specific resource set. <c>IStringLocalizer&lt;PublicResource&gt;</c>
/// resolves keys from <c>Resources/Localization/PublicResource.{culture}.resx</c>. Strings unique to the
/// account, public landing, student, and error pages live here; cross-cutting chrome (buttons, labels)
/// lives in <see cref="SharedResource"/>.
/// </summary>
internal sealed class PublicResource;
