// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// TS-001 — one option row for OptionPicker<TValue>. Color drives a leading element-dot (discipline),
// AvatarUrl a leading avatar (teacher); a plain option supplies neither.
public sealed record PickerOption<TValue>(TValue Value, string Label, string? Color = null, string? AvatarUrl = null, string? Detail = null);
