// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Localization;

/// <summary>
/// Anchor type for the admin-area, page-specific resource set. <c>IStringLocalizer&lt;AdminResource&gt;</c>
/// resolves keys from <c>Resources/Localization/AdminResource.{culture}.resx</c>. Strings unique to a
/// single admin page live here; cross-cutting chrome (buttons, labels) lives in <see cref="SharedResource"/>.
/// </summary>
internal sealed class AdminResource;
