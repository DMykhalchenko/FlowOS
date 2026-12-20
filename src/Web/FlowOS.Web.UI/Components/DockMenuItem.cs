// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Components;

namespace FlowOS.Web.Components;

// One row of the menu a key opens over itself (#9483, boards StudentCardMore / DeskStudentCardMore). IconName is a FlowIcon name; TestId is the row's data-testid.
public sealed record DockMenuItem(string Label, string IconName, EventCallback OnClick, string? TestId = null);
