// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Relationships;

// The key of a «Попит» discipline row (D52-X63c): «Створити» as before, «Шукати викладача» where nobody in the space leads the discipline, or no key while a request for it is open.
public enum SeekKeyState
{
    None,
    Offer,
    Open,
}
