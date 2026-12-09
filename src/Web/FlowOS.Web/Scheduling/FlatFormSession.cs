// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Scheduling;

// What a flat create form keeps in the circuit across «Активувати Pro» (#12419): the key leaves for the plans and what was typed is put back when the same address opens
// again, as the event wizard does (EventWizardSession). Scoped: one circuit, one person; nothing here is written to a store.
public sealed class FlatFormSession
{
    private (string Address, Guid Owner, object Draft)? _held;

    public void Hold(string address, Guid owner, object draft) => _held = (address, owner, draft);

    // Taken once, by the form that held it. The address carries what the form was opened for (a tapped calendar time, a student, a copied class) and the owner whose it is:
    // an open that differs in either starts clean rather than with another opening's text. The other form's draft is left where it is.
    public T? Take<T>(string address, Guid owner) where T : class
    {
        if (_held is not { Draft: T draft } held)
            return null;

        _held = null;
        return held.Address == address && held.Owner == owner ? draft : null;
    }
}
