using FlowOS.Web.Conversations;

namespace FlowOS.Tests.Component;

// #7450 (D24-C3) — a chosen template becomes a draft: the substitutions the context knows are put in, the rest stay as written.
public sealed class TemplateDraftTests
{
    private static readonly DateTimeOffset Start = new(2026, 10, 20, 7, 0, 0, TimeSpan.Zero);
    private static string When(DateTimeOffset t) => t.ToString("dd.MM HH:mm");

    private static ClassCard Card(DateTimeOffset? start = null) =>
        new(Guid.NewGuid(), "Вечірня віньяса", start ?? Start, null, null, false);

    [Fact]
    public void EverythingTheContextKnows_IsPutIn()
    {
        var draft = TemplateDraft.Fill("Привіт, {{name}}! {{class}} — {{time}} ({{space}}).", "Ірина", "Простір Дихання", Card(), When);

        Assert.Equal("Привіт, Ірина! Вечірня віньяса — 20.10 07:00 (Простір Дихання).", draft);
    }

    [Fact]
    public void WhatTheContextDoesNotKnow_StaysAsWritten_NotBlank()
    {
        var draft = TemplateDraft.Fill("Привіт, {{name}}! {{class}} — {{time}} ({{space}}).", null, null, null, When);

        Assert.Equal("Привіт, {{name}}! {{class}} — {{time}} ({{space}}).", draft);
    }

    [Fact]
    public void AClassWithNoTimeFillsTheTitle_AndLeavesTheTime()
        => Assert.Equal("Вечірня віньяса о {{time}}", TemplateDraft.Fill("{{class}} о {{time}}", null, null, Card() with { StartUtc = null }, When));

    [Fact]
    public void ABlankName_IsNotAName()
        => Assert.Equal("Привіт, {{name}}", TemplateDraft.Fill("Привіт, {{name}}", "  ", null, null, When));

    [Fact]
    public void ABodyWithAKeyThatHasLeftTheList_StillFills_AndLeavesThatKey()
        => Assert.Equal("Ірина {{retired}}", TemplateDraft.Fill("{{name}} {{retired}}", "Ірина", null, null, When));

    [Fact]
    public void AValueIsNeverReadAgainAsAToken()
        => Assert.Equal("{{class}}", TemplateDraft.Fill("{{name}}", "{{class}}", null, Card(), When));
}
