# FlowClientPicker — spec (folded)

| field | value |
|---|---|
| **Type** | `FlowClientPicker` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/FlowClientPicker.razor` |
| **Status** | **folded** → see [`FlowEntityPicker`](../FlowEntityPicker/spec.md) |

Search+select → FlowEntityPicker<Client>.

This component is **not a separate blueprint** — its behaviour is documented under **[FlowEntityPicker](../FlowEntityPicker/spec.md)**. Retire/migrate per the consolidation (component-canon; #1881 summary).

**#6245 — inline create-new-person.** The one behaviour that lives here rather than in `FlowEntityPicker` itself: this component is the current sole caller of `FlowEntityPicker`'s `EmptyActions` slot, supplying a create-new-person form over `ICrmAdminClient.CreateClientAsync` (name-only per #6123, email/phone optional) on the no-match state. See `FlowEntityPicker`'s spec for the slot itself.
