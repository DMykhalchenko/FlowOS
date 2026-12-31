// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Settings;

/// <summary>The value as it stands after a change was asked for, and why it was refused when it was: words for under the field, in the person's language.</summary>
public sealed record SettingSaved(string Value, string? Refusal = null);
