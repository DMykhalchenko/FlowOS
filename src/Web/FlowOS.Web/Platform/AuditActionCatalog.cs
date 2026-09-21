// SPDX-License-Identifier: Apache-2.0
using System.Reflection;
using FlowOS.Modules.Platform.Domain.Audit;

namespace FlowOS.Web.Platform;

/// <summary>
/// Every action key the operator trail can hold, read off <see cref="OperatorAuditActions"/> itself — so the
/// audit-log filter offers exactly what an action can WRITE, and a constant added there appears here with no
/// second list to forget. The page's phrases are the only part written by hand (spec → *Discrepancies*).
/// </summary>
public static class AuditActionCatalog
{
    public static IReadOnlyList<string> Keys { get; } = [.. typeof(OperatorAuditActions)
        .GetFields(BindingFlags.Public | BindingFlags.Static)
        .Where(f => f.IsLiteral && f.FieldType == typeof(string))
        .Select(f => (string)f.GetRawConstantValue()!)];
}
