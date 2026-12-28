// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Settings;

// One row as the list draws it: where it goes, whether it is the open one, whether a hard gate holds it shut. A row of a collection (D52-P9: «Галерея») also carries the first photos as a preview and how many there are.
public sealed record SettingsRowView(string Label, string Href, bool IsActive, bool IsLocked, IReadOnlyList<string>? PreviewRefs = null,
    // D52-V2a (#9982, board SettingsPlaceTeach): a second line under the label («7 нових записів за 4 тижні»), a value before the chevron («4 з 6», terracotta while open), and — when Action is set — a row that is a
    // BUTTON raising that action instead of a link (it opens a sheet of the page, not another route).
    string? Sub = null, string? Value = null, bool ValueIsOpen = false, string? Action = null,
    // #13632: the glyph of a card row (FlowIcon). On a card the Value and the Sub are one second line under the label.
    string? Icon = null,
    // #10874: a word of the row's own action («Копіювати») drawn where the chevron stands.
    string? Key = null);
