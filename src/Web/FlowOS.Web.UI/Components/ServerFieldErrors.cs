// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using Microsoft.AspNetCore.Components.Forms;

namespace FlowOS.Web.Components;

// D45-V8 (#7650): a domain refusal that belongs to a field is shown UNDER that field, not in a general message above the
// buttons. The form owns one of these next to its EditContext, maps the LOGICAL field names of DomainErrorFields to its own
// inputs, and asks TryPlace what to do with a key: true = it is on its field (the field's own message line draws it), false =
// the caller shows it as a general message. A message put here is cleared when the person edits that field or validates again,
// so a fixed field does not keep a stale server verdict.
public sealed class ServerFieldErrors
{
    private readonly EditContext _context;
    private readonly ValidationMessageStore _store;
    private readonly Dictionary<string, FieldIdentifier> _fields = new(StringComparer.Ordinal);

    public ServerFieldErrors(EditContext context)
    {
        _context = context;
        _store = new ValidationMessageStore(context);
        context.OnValidationRequested += (_, _) => _store.Clear();
        context.OnFieldChanged += (_, e) =>
        {
            _store.Clear(e.FieldIdentifier);
            context.NotifyValidationStateChanged();
        };
    }

    // Names the input a logical field of DomainErrorFields.Names lives in on THIS form. Call again to re-map (a field that is
    // drawn only in one mode must be mapped only while it is drawn, or its message would land on an input nobody sees).
    public ServerFieldErrors Map(string logicalField, object model, string propertyName)
    {
        _fields[logicalField] = new FieldIdentifier(model, propertyName);
        return this;
    }

    public void Unmap(string logicalField) => _fields.Remove(logicalField);

    public bool TryPlace(string? code, string message)
    {
        if (DomainErrorFields.FieldOf(code) is not { } logical || !_fields.TryGetValue(logical, out var field))
            return false;

        _store.Clear(field);
        _store.Add(field, message);
        _context.NotifyValidationStateChanged();
        return true;
    }
}
