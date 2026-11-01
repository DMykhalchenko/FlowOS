// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Scheduling.Domain.ValueObjects;

// DEC-255 D21-S2 — «Це заняття / Усі в серії». Persisted as a string.
public enum SubstitutionScope
{
    ThisClass,
    WholeSeries,
}
