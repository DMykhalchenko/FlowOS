// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Scheduling;

// DEC-406 (#10259) — the id the NEXT single class created on this circuit is born with. A Google Meet class has its Google event made BEFORE the class, under an event id derived from the id the class
// will have (GoogleEventIds), so the class's own calendar push — which inserts under the same id — is refused with a 409 instead of adding a second event. The create page reserves the id, the
// schedule admin client takes it for the one create call that follows (and clears it), and a series never takes one. Scoped to the circuit, like the client that reads it.
public sealed class PendingSlotId
{
    private Guid? _id;

    public void Reserve(Guid id) => _id = id;

    public Guid? Take()
    {
        var id = _id;
        _id = null;
        return id;
    }
}
