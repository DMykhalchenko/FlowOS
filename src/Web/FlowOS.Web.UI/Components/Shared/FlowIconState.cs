// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// D33-I2 (DEC-300) — the optional status mark a FlowIcon carries in its top-right corner. `None`
// renders the base glyph unchanged. `TakeDot`/`FireDot` are the only coloured signs (--take / --fire);
// the rest take the base's own currentColor. The 14 base+state PAIRS that use these (calendar+plus,
// person+check, …, D33-I3, #7548) are the `pair:*` bases of FlowIcon.razor; this enum is the mechanism.
public enum FlowIconState
{
    None = 0,
    Plus,
    Check,
    Clock,
    Cross,
    TakeDot,
    FireDot,
}
