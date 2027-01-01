// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Relationships;

/// <summary>Whose link the «Шукаю» form was opened from (D52-X63): a space's (<c>/s/{slug}/шукаю</c>) a teacher's (<c>/p/{slug}/шукаю</c>), or neither (<c>/шукаю</c>).</summary>
public enum SeekTargetKind
{
    Space = 1,
    Teacher = 2,
    General = 3
}
