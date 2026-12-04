// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Relationships.Domain.ValueObjects;

// The optional «Рівень» of a «Шукаю» request — the two chips of the SeekForm boards (D52-X63). Persisted as a STRING, so the
// numbers carry no storage meaning; they start at 1 so that no level is default(SeekLevel).
public enum SeekLevel
{
    Beginner = 1,
    Experienced = 2,
}
