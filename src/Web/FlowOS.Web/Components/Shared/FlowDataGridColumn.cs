// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Components;

namespace FlowOS.Web.Components.Shared;

public sealed class FlowDataGridColumn<TItem>
    where TItem : notnull
{
    public required string Header { get; init; }

    public Func<TItem, object?>? Value { get; init; }

    public RenderFragment<TItem>? Template { get; init; }

    internal string GetText(TItem item)
        => Value?.Invoke(item)?.ToString() ?? string.Empty;
}
