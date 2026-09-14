// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// #5606 — a pinned action row at the foot of FlowSelect's desktop listbox (e.g. "+ Add teacher"), for
// extending the roster the select draws from without leaving the page. Desktop only: a native <select>
// cannot carry a non-<option> row, so a caller offering this should keep its own mobile fallback.
public sealed record FlowSelectTrailingAction(string Label, Func<Task> OnClick);
