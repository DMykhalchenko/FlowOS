// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Conversion;

/// <summary>
/// Who is asking, on the board BringFlowOS (D36-B1, DEC-312): «Я власник · Я викладач · Я учень — хочу, щоб мій
/// простір був тут». Persisted as the NAME (a string column), so a value may be added anywhere; the numbers are
/// written out anyway so the order a reader sees is the order the form draws.
/// </summary>
public enum ConversionLeadRole
{
    Owner = 1,
    Teacher = 2,
    Student = 3,
}
