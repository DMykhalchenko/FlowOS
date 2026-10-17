using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Domain;

// #7450 (D24-C3, DEC-363) — a template is a DRAFT: a title, and a body that could be sent as it stands, with substitutions from a fixed list.
public sealed class UserMessageTemplateTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 17, 12, 0, 0, TimeSpan.Zero);
    private static readonly ConversationParty Owner = ConversationParty.Person(PlatformActorId.New());

    private static string KeyOf(Action act) => Assert.Throws<InvalidOperationException>(act).Message;

    [Fact]
    public void ATemplate_KeepsItsOwner_TitleAndBody_TrimmedAndTimed()
    {
        var template = UserMessageTemplate.Create(Owner, "  Нагадування  ", "  Привіт, {{name}}!  ", Now);

        Assert.Equal((Owner, "Нагадування", "нагадування", "Привіт, {{name}}!"), (template.Owner, template.Title, template.TitleKey, template.Body));
        Assert.Equal((Now, Now), (template.CreatedAt, template.UpdatedAt));
        Assert.Empty(template.DomainEvents);
    }

    [Fact]
    public void TwoTitlesThatDifferOnlyInCase_AreOneKey()
        => Assert.Equal(TemplateTitle.Create("Нагадування").Key, TemplateTitle.Create(" нАГАДУВАННЯ ").Key);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("​​")]
    public void ABlankTitle_IsRefused(string? title)
        => Assert.Equal("conversations.template_title_empty", KeyOf(() => UserMessageTemplate.Create(Owner, title, "Текст", Now)));

    [Fact]
    public void ATitleOfSixtySigns_IsFine_AndOneMoreIsTooLong()
    {
        UserMessageTemplate.Create(Owner, new string('а', TemplateTitle.MaxTextElements), "Текст", Now);

        Assert.Equal("conversations.template_title_too_long",
            KeyOf(() => UserMessageTemplate.Create(Owner, new string('а', TemplateTitle.MaxTextElements + 1), "Текст", Now)));
    }

    [Fact]
    public void ATitleCountsWhatAPersonSeesAsOneSign()
        => UserMessageTemplate.Create(Owner, string.Concat(Enumerable.Repeat("👍", TemplateTitle.MaxTextElements)), "Текст", Now);

    [Theory]
    [InlineData(null, "conversations.message_empty")]
    [InlineData("   ", "conversations.message_empty")]
    public void ABodyThatCouldNotBeSent_IsRefusedAsAMessageWould(string? body, string key)
        => Assert.Equal(key, KeyOf(() => UserMessageTemplate.Create(Owner, "Назва", body, Now)));

    [Fact]
    public void ABodyTooLongForAMessage_IsRefusedAsAMessageWouldBe()
        => Assert.Equal("conversations.message_too_long",
            KeyOf(() => UserMessageTemplate.Create(Owner, "Назва", new string('а', MessageText.MaxTextElements + 1), Now)));

    [Fact]
    public void EveryKnownSubstitution_IsAccepted_InAnySpacing()
    {
        var body = string.Join(' ', TemplateSubstitution.All.Select(k => "{{" + k + "}}")) + " {{ name }}";

        var template = UserMessageTemplate.Create(Owner, "Всі", body, Now);

        Assert.Equal(TemplateSubstitution.All, TemplateBody.Create(template.Body).Substitutions);
    }

    [Theory]
    [InlineData("Привіт, {{surname}}")]
    [InlineData("{{NAME}}")]
    public void ASubstitutionOutsideTheList_IsRefusedWhenSaved_NotWhenSent(string body)
        => Assert.Equal("conversations.template_substitution_unknown", KeyOf(() => UserMessageTemplate.Create(Owner, "Назва", body, Now)));

    [Theory]
    [InlineData("Дужки {просто} {{ це не підстановка! }} лишаються текстом")]
    [InlineData("Одинарні {name} дужки — теж текст")]
    public void DoubleBracesThatAreNotASubstitutionToken_AreJustText(string body)
        => Assert.Empty(TemplateBody.Create(body).Substitutions);

    [Fact]
    public void Filling_PutsInWhatTheContextKnows_AndLeavesTheRestAsWritten()
    {
        var template = UserMessageTemplate.Create(Owner, "Нагадування", "Привіт, {{name}}! Чекаємо на {{class}} о {{time}} у {{space}}.", Now);

        var filled = template.Fill(new Dictionary<string, string> { ["name"] = "Ірина", ["space"] = "Простір Дихання" });

        Assert.Equal("Привіт, Ірина! Чекаємо на {{class}} о {{time}} у Простір Дихання.", filled);
    }

    [Fact]
    public void Filling_ASubstitutionUsedTwice_FillsBoth_AndAValueIsNeverReReadAsAToken()
    {
        var template = UserMessageTemplate.Create(Owner, "Двічі", "{{name}}, {{name}}!", Now);

        var filled = template.Fill(new Dictionary<string, string> { ["name"] = "{{class}}" });

        Assert.Equal("{{class}}, {{class}}!", filled);
    }

    // A key can leave the list after a template was saved with it; the template must stay readable and usable, not become a template nobody can open.
    [Fact]
    public void ABodyStoredWithAKeyThatHasSinceLeftTheList_IsStillReadable_AndFillsWhatItCan()
    {
        var template = UserMessageTemplate.Create(Owner, "Старий", "Привіт, {{name}}", Now);
        typeof(UserMessageTemplate).GetProperty(nameof(UserMessageTemplate.Body))!.SetValue(template, "Привіт, {{name}}! {{retired}}");

        var filled = template.Fill(new Dictionary<string, string> { ["name"] = "Ірина" });

        Assert.Equal("Привіт, Ірина! {{retired}}", filled);
        Assert.Equal(["name", "retired"], TemplateBody.FromStored(template.Body).Substitutions);
    }

    [Fact]
    public void Editing_ReplacesTitleAndBody_AndMovesOnlyTheUpdatedTime()
    {
        var template = UserMessageTemplate.Create(Owner, "Старе", "Старий текст", Now);
        var later = Now.AddDays(1);

        template.Edit("Нове", "Новий текст, {{class}}", later);

        Assert.Equal(("Нове", "нове", "Новий текст, {{class}}", Now, later), (template.Title, template.TitleKey, template.Body, template.CreatedAt, template.UpdatedAt));
    }

    [Fact]
    public void AFailedEdit_ChangesNothing()
    {
        var template = UserMessageTemplate.Create(Owner, "Старе", "Старий текст", Now);

        Assert.Equal("conversations.template_substitution_unknown", KeyOf(() => template.Edit("Нове", "{{nope}}", Now.AddDays(1))));

        Assert.Equal(("Старе", "Старий текст", Now), (template.Title, template.Body, template.UpdatedAt));
    }
}
