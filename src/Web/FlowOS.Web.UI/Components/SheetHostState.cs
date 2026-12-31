// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Components;

namespace FlowOS.Web.Components;

// #6831, component-canon §4d — where a sheet's panel is RENDERED. A sheet is opened from inside a page, and
// a page can sit inside a stacking context (FlowMasterDetail's detail pane is `position: fixed; z-index: 1`),
// where no z-index lifts a panel above the dock (§6b, #2494). So a FlowSheet registers its content here and
// FlowSheetHost, mounted once at the shell root, renders it: the panel is a sibling of the dock, never
// beneath it. Scoped per circuit, like ShellDockState.
public sealed class SheetHostState
{
    private readonly List<SheetEntry> _entries = [];
    private readonly List<(Guid Id, Func<Task> Close)> _inPlace = [];

    public IReadOnlyList<SheetEntry> Entries => _entries;

    /// False until a <see cref="FlowSheetHost"/> is mounted; a FlowSheet then renders its own panel in place.
    public bool HasHost { get; private set; }

    /// A PICKER sheet (a choice from a list, a time — D47) is modal and carries its own «Скасувати · Готово» in its head, so the page's dock is not shown while it is up (boards
    /// SelectPhone / SelectPhoneMulti, PickerRules). An ACTION sheet keeps the dock and makes its keys the sheet's (RentRequest, HostingRequest) — that is ShellDockState.EnterOver.
    public bool DockHidden => _entries.Any(e => e.HidesDock);

    /// <summary>#10944 — some sheet is up. A phone shows the dock under an open sheet only when a dock context (the sheet's own keys) has taken the app navigation's place (ShellDockState.ContextActive); otherwise FlowDock hides it.</summary>
    public bool AnyOpen => _entries.Count > 0;

    /// <summary>D52-K22 — some sheet is up that does not keep the app navigation: a phone filter's value sheet keeps the dock above it (D13-L1).</summary>
    public bool AnyBareOpen => _entries.Any(e => !e.KeepsDock);

    public event Action? Changed;

    /// <summary>How the sheet on top is closed when no host is mounted and sheets draw where they were put; null when none is up. The app shell asks it for the phone's «back» (#13892).</summary>
    public Func<Task>? CloseInPlace => _inPlace.Count > 0 ? _inPlace[^1].Close : null;

    public event Action? InPlaceChanged;

    public void ShowInPlace(Guid id, Func<Task> close)
    {
        if (_inPlace.Any(e => e.Id == id))
            return;

        _inPlace.Add((id, close));
        InPlaceChanged?.Invoke();
    }

    public void Attach()
    {
        HasHost = true;
        Changed?.Invoke();
    }

    public void Detach()
    {
        HasHost = false;
        _entries.Clear();
        Changed?.Invoke();
    }

    public void Upsert(SheetEntry entry)
    {
        var index = _entries.FindIndex(e => e.Id == entry.Id);
        if (index < 0)
            _entries.Add(entry);
        else
            _entries[index] = entry;
        Changed?.Invoke();
    }

    public void Remove(Guid id)
    {
        if (_entries.RemoveAll(e => e.Id == id) > 0)
            Changed?.Invoke();
        if (_inPlace.RemoveAll(e => e.Id == id) > 0)
            InPlaceChanged?.Invoke();
    }
}

public sealed record SheetEntry(Guid Id, RenderFragment Content, string Label, string? LabelledBy, string? CssClass, Func<Task> OnClose, Func<Task>? OnOpened, bool HidesDock = false, bool KeepsDock = false);
