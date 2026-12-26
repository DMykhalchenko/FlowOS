// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace FlowOS.Web.Components;

/// <summary>One page action of a screen — the phone dock's «Дії» column (D52-K5) draws it as a flat plaque with <see cref="Label"/> and a round key, the head of the screen from 1024 px (D52-K4) as a round key with the one-word <see cref="HeadLabel"/> under it and the full text as <see cref="AriaLabel"/>. The create action is the one with the green «+». A <see cref="Disabled"/> action stays in the column — dashed, never faded and never gone (D52-K5b, K5e): a key that vanishes moves the others. One list per screen feeds both, so they cannot drift apart.</summary>
public sealed record DockPageAction(string Label, string Icon, bool Create = false, string? Href = null, EventCallback OnClick = default, string? HeadLabel = null, string? AriaLabel = null, bool Disabled = false)
{
    /// <summary>D52-K22: the screen's primary action though it creates nothing («Знайти», «Шукаю»). A create action is primary by itself.</summary>
    public bool Primary { get; init; }

    /// <summary>The icon below 1024 px where the word has its own one (D52-K22: the compass «Знайти», the megaphone «Шукаю»). Null: <see cref="Icon"/>. Empty: the word alone.</summary>
    public string? CompactIcon { get; init; }

    /// <summary>The word below 1024 px. Null: <see cref="HeadLabel"/>, else <see cref="Label"/>.</summary>
    public string? CompactLabel { get; init; }

    public bool IsPrimary => Primary || Create;

    public string CompactText => CompactLabel ?? HeadLabel ?? Label;

    public string CompactGlyph => CompactIcon ?? Icon;

    /// <summary>WCAG 2.5.3: the accessible name of a key below 1024 px contains the word written on it.</summary>
    public string CompactName
    {
        get
        {
            var full = AriaLabel ?? Label;
            return full.Contains(CompactText, StringComparison.CurrentCultureIgnoreCase) ? full : $"{CompactText}: {full}";
        }
    }
}

/// <summary>A screen's filter, as the dock's facet column shows it (boards DockActionsFilter, DockActionsPeriod, DockActionsSearch): the categories with their current choice, and how the screen hears a change. It owns no data — the screen does.</summary>
public sealed record DockFilter(IReadOnlyList<FilterCategory> Categories, EventCallback<FilterChange> OnChange, EventCallback OnReset = default);

/// <summary>What a screen hands to the dock's «Дії» key: its page actions and its filter. The key exists only while a screen has registered one; with no <see cref="Filter"/> the column has no «Фільтр» row.</summary>
public sealed record DockPageActions(IReadOnlyList<DockPageAction> Actions, DockFilter? Filter = null);

// The phone dock's fourth key «Дії» (D52-K5, boards DockActions*). A screen registers what it offers; the dock draws the key only for a screen that did, and only below 768 px (the stylesheet decides the width, so
// this service knows nothing of it). Scoped per circuit like ShellDockState. The owner token is the registering component: Clear(owner) is a no-op when another screen has registered since, which is what
// happens on a navigation — the new page's registration arrives BEFORE the old one is disposed.
public sealed class ShellActionsState
{
    private object? _owner;
    private string _signature = string.Empty;

    public event Action? Changed;

    public DockPageActions? Current { get; private set; }

    /// <summary>The filter row's «Пошук» chip asks the dock for its search field, which stands above the keyboard (D52-K22, board DockPrimarySearch).</summary>
    public event Action? SearchRequested;

    public void OpenSearch() => SearchRequested?.Invoke();

    /// <summary>Registers (or replaces) the screen's actions. A call with the same owner and signature changes nothing and raises nothing, so a screen may call it on every render.</summary>
    public void Set(object owner, string signature, DockPageActions actions)
    {
        if (ReferenceEquals(_owner, owner) && _signature == signature && Current is not null)
            return;
        _owner = owner;
        _signature = signature;
        Current = actions;
        Changed?.Invoke();
    }

    /// <summary>Withdraws what <paramref name="owner"/> registered; a registration of another screen is left alone.</summary>
    public void Clear(object owner)
    {
        if (!ReferenceEquals(_owner, owner) || Current is null)
            return;
        _owner = null;
        _signature = string.Empty;
        Current = null;
        Changed?.Invoke();
    }
}
