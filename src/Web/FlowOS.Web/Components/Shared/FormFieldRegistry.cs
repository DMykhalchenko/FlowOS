// SPDX-License-Identifier: Apache-2.0
using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Components.Forms;

namespace FlowOS.Web.Components.Shared;

// The fields of one EditForm, in the order they were drawn, for the form-level half of validation (D45-V3, #7649): the summary names them
// and the first invalid one takes the focus. A field joins by one Register call when it is drawn and leaves by disposing the handle; the
// registry hangs off the EditContext, so a form needs no wrapper and a field needs no cascading parameter.
public sealed class FormFieldRegistry
{
    private static readonly ConditionalWeakTable<EditContext, FormFieldRegistry> Registries = new();

    private readonly List<Entry> _entries = [];

    public static FormFieldRegistry For(EditContext editContext) => Registries.GetValue(editContext, static _ => new FormFieldRegistry());

    // The registered fields, in the order they were drawn. A snapshot: it does not change under the reader.
    public IReadOnlyList<Entry> Fields
    {
        get
        {
            lock (_entries)
                return [.. _entries];
        }
    }

    // Raised when a field joins or leaves, so a summary that lists them redraws.
    public event Action? Changed;

    // The label is a function and not a string so a summary reads it when it draws: a locale switch must not leave a stale name behind.
    public IDisposable Register(FieldIdentifier field, string elementId, Func<string> label, Func<ValueTask> focus)
    {
        var entry = new Entry(field, elementId, label, focus);
        lock (_entries)
            _entries.Add(entry);

        Changed?.Invoke();
        return new Handle(this, entry);
    }

    // ElementId is the id of the input in the page, so a link to the field is a real anchor that works before any script does.
    public sealed record Entry(FieldIdentifier Field, string ElementId, Func<string> Label, Func<ValueTask> Focus);

    private sealed class Handle(FormFieldRegistry owner, Entry entry) : IDisposable
    {
        private bool _disposed;

        public void Dispose()
        {
            if (_disposed)
                return;

            _disposed = true;
            lock (owner._entries)
                owner._entries.Remove(entry);

            owner.Changed?.Invoke();
        }
    }
}
