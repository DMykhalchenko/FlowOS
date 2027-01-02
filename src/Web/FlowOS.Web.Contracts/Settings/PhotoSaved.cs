// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Settings;

/// <summary>The address of the photo as it stands after a change was asked for (null when there is none), and why it was refused when it was: words for the person, in their language.</summary>
public sealed record PhotoSaved(string? PhotoSrc, string? Refusal = null);
