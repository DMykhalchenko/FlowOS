// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Localization;

/// <summary>
/// Anchor type for the shared, cross-page resource set. <c>IStringLocalizer&lt;SharedResource&gt;</c>
/// resolves keys from <c>Resources/Localization/SharedResource.{culture}.resx</c>. Page-specific
/// strings use their own per-page resource; common chrome (buttons, labels) lives here.
/// </summary>
internal sealed class SharedResource;
