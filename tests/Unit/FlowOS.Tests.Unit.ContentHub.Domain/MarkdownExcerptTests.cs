// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.ContentHub.Domain;

/// <summary>D52-X36 — the one-line excerpt under a page's title in a space's «Сторінки» list: the first paragraph that has text, without markup, about a hundred characters.</summary>
public sealed class MarkdownExcerptTests
{
    private static readonly DateTimeOffset Moment = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void TheFirstParagraphWithText_IsTheLine_AndTheNextParagraphIsNot()
        => Assert.Equal("Що взяти і як дістатися.", MarkdownExcerpt.FirstParagraphOf("**Що взяти** і як [дістатися](https://example.com).\n\nДругий абзац.", 100));

    [Fact]
    public void AHeadingLine_IsNotAParagraph_AndTheTextUnderItIsUsed()
    {
        Assert.Equal("Текст під заголовком.", MarkdownExcerpt.FirstParagraphOf("# Заголовок\n\nТекст під заголовком.", 100));
        Assert.Equal("Текст одразу під заголовком.", MarkdownExcerpt.FirstParagraphOf("## Заголовок\nТекст одразу під заголовком.", 100));
    }

    [Fact]
    public void AParagraphThatIsOnlyAnImage_IsPassedOver()
        => Assert.Equal("Підпис нижче.", MarkdownExcerpt.FirstParagraphOf("![фото](https://example.com/a.jpg)\n\nПідпис нижче.", 100));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \n\n  ")]
    [InlineData("![фото](https://example.com/a.jpg)")]
    [InlineData("# Лише заголовок")]
    public void WhatHasNoText_HasNoLine(string? markdown)
        => Assert.Null(MarkdownExcerpt.FirstParagraphOf(markdown, 100));

    [Fact]
    public void ALongParagraph_IsCutAtAWord_AndClosedWithAnEllipsis()
    {
        var line = MarkdownExcerpt.FirstParagraphOf(string.Join(' ', Enumerable.Repeat("слово", 60)), 100);

        Assert.NotNull(line);
        Assert.EndsWith("…", line, StringComparison.Ordinal);
        Assert.InRange(line!.Length, 90, 101);
        Assert.DoesNotContain("слов…", line, StringComparison.Ordinal);
    }

    [Fact]
    public void ATextThatFits_IsKeptWhole_WithNoEllipsis()
        => Assert.Equal("Коротко.", MarkdownExcerpt.FirstParagraphOf("Коротко.", 100));

    [Fact]
    public void TheDescriptionExcerpt_KeepsItsOwnBehaviour_AfterTheSharedHelper()
    {
        var text = string.Join(' ', Enumerable.Repeat("слово", 80));
        var description = SeoMetadata.Empty.Effective("Назва", text, null).Description;

        Assert.EndsWith("…", description, StringComparison.Ordinal);
        Assert.InRange(description.Length, 140, SeoMetadata.DescriptionExcerptMaxLength + 1);
    }

    [Fact]
    public void ATenantPage_ReadsItsListExcerpt_FromItsFirstRichTextBlock()
    {
        var page = ContentPage.Create(TenantId.New(), Slug.Create("pravyla"), "Правила",
            [ContentBlock.CreateRichText(0, new RichTextPayload("Запізнення, скасування.\n\nЩе."))], Moment);

        Assert.Equal("Запізнення, скасування.", page.ListExcerpt);
    }

    [Fact]
    public void AnActorPage_ReadsItsListExcerpt_AndAPageWithNoTextHasNone()
    {
        var page = PlatformContentPage.Create(new PlatformActorId(Guid.NewGuid()), Slug.Create("pro-mene"), "Про мене", Moment);
        Assert.Null(page.ListExcerpt);

        page.UpdateContent("Про мене", [ContentBlock.CreateRichText(0, new RichTextPayload("Практика *повертає* дихання."))], null, Moment);
        Assert.Equal("Практика повертає дихання.", page.ListExcerpt);
    }
}
