// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Markdig;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace FlowOS.Modules.Platform.Infrastructure.Subscriptions;

/// <summary>
/// <see cref="ISigningDocumentRenderer"/> implementation for #6035, backed by PDFsharp (owner-approved
/// 2026-09-21). Every byte this class itself controls derives from its input, never the wall clock or a
/// random source — see <see cref="PdfTextFlow"/>'s remarks for the one thing that does still vary between
/// two calls (a tag PDFsharp itself randomises, with no public override) and why it doesn't matter for how
/// this renderer is actually used.
/// </summary>
public sealed class PdfSharpSigningDocumentRenderer : ISigningDocumentRenderer
{
    private const string FontFamily = "FlowOS Signing Document";

    static PdfSharpSigningDocumentRenderer()
    {
        // Must be set exactly once, before any font operation (PDFsharp's own requirement) — a static
        // constructor runs once per process regardless of how many times this class is registered/resolved.
        GlobalFontSettings.FontResolver ??= new SigningDocumentFontResolver();
    }

    public Task<RenderedSigningDocument> RenderPeriodActAsync(
        PeriodActRenderInput input, CancellationToken cancellationToken = default)
    {
        using var document = NewDocument(input.IssuedAt);
        var flow = new PdfTextFlow(document, FontFamily);

        flow.DrawTitle("АКТ приймання-передачі послуг");
        flow.DrawParagraph($"Рахунок № {input.InvoiceReference} від {FormatDate(input.IssuedAt)}");
        flow.DrawParagraph($"Період: {FormatPeriod(input.Period)}");
        flow.DrawParagraph($"Сума: {FormatAmount(input.AmountKopecks)}");
        flow.DrawParagraph($"Замовник: {input.SubjectDisplayName}");
        flow.DrawSpacer(12);
        DrawSignerBlock(flow, input.Signer);

        return Task.FromResult(Finish(flow));
    }

    public Task<RenderedSigningDocument> RenderLicenceContractAsync(
        LicenceContractRenderInput input, CancellationToken cancellationToken = default)
    {
        using var document = NewDocument(input.Text.EffectiveFrom);
        var flow = new PdfTextFlow(document, FontFamily);

        flow.DrawTitle(input.Text.Title);
        flow.DrawParagraph($"Версія {input.Text.Version.ToString(CultureInfo.InvariantCulture)} " +
            $"від {FormatDate(input.Text.EffectiveFrom)}");
        flow.DrawSpacer(8);

        foreach (var block in Markdown.Parse(input.Text.BodyMarkdown))
            DrawBlock(flow, block);

        flow.DrawSpacer(12);
        flow.DrawParagraph($"Замовник: {input.SubjectDisplayName}");
        DrawSignerBlock(flow, input.Signer);

        return Task.FromResult(Finish(flow));
    }

    private static PdfDocument NewDocument(DateTimeOffset asOf)
    {
        var document = new PdfDocument();
        // Fixed, input-derived Info fields — never DateTime.Now/Guid.NewGuid() — so the byte stream is
        // reproducible for the same input. PDFsharp itself does not add a randomised trailer /ID.
        document.Info.CreationDate = asOf.UtcDateTime;
        document.Info.ModificationDate = asOf.UtcDateTime;
        document.Info.Creator = "FlowOS";
        document.Info.Author = "FlowOS";
        return document;
    }

    private static RenderedSigningDocument Finish(PdfTextFlow flow)
    {
        var bytes = flow.Save();
        return new RenderedSigningDocument(bytes, Convert.ToHexStringLower(SHA256.HashData(bytes)));
    }

    private static void DrawSignerBlock(PdfTextFlow flow, SigningIdentity signer)
    {
        flow.DrawParagraph($"Підписант: {signer.FullName} ({FormatRole(signer.Role)})" +
            (string.IsNullOrWhiteSpace(signer.TaxIdentifier) ? "" : $", РНОКПП/ЄДРПОУ {signer.TaxIdentifier}"));
        flow.DrawSpacer(24);
        flow.DrawParagraph("Підпис: _________________________");
    }

    private static string FormatRole(SignerRole role) => role switch
    {
        SignerRole.AccountHolder => "власник акаунта",
        SignerRole.AuthorizedRepresentative => "уповноважений представник",
        _ => role.ToString(),
    };

    private static string FormatPeriod(BillingPeriod period) => period switch
    {
        BillingPeriod.Month => "1 місяць",
        BillingPeriod.SixMonth => "6 місяців",
        BillingPeriod.Year => "1 рік",
        _ => period.ToString(),
    };

    private static string FormatAmount(long amountKopecks)
        => (amountKopecks / 100m).ToString("F2", CultureInfo.InvariantCulture) + " грн";

    private static string FormatDate(DateTimeOffset value) => value.UtcDateTime.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    // Flattens the subset of CommonMark this renderer supports (headings, paragraphs, lists, thematic
    // breaks; quotes and any other container recurse into their children as plain paragraphs). A block
    // this doesn't recognise (a fenced code block, an HTML block, a table) is skipped rather than crashing
    // the render — a deliberate, bounded first version, not a silent gap: the licence-contract draft is
    // owner-authored prose, not code samples or tables.
    private static void DrawBlock(PdfTextFlow flow, Block block)
    {
        switch (block)
        {
            case HeadingBlock heading:
                flow.DrawHeading(ExtractText(heading.Inline), heading.Level);
                break;
            case ParagraphBlock paragraph:
                flow.DrawParagraph(ExtractText(paragraph.Inline));
                break;
            case ThematicBreakBlock:
                flow.DrawSpacer(8);
                break;
            case ListBlock list:
                var index = 1;
                foreach (var entry in list)
                {
                    if (entry is not ListItemBlock item)
                        continue;

                    var prefix = list.IsOrdered ? index.ToString(CultureInfo.InvariantCulture) + "." : "•";
                    foreach (var child in item)
                    {
                        if (child is ParagraphBlock itemParagraph)
                            flow.DrawListItem(ExtractText(itemParagraph.Inline), prefix);
                        else
                            DrawBlock(flow, child);
                    }

                    index++;
                }

                break;
            case ContainerBlock container:
                foreach (var child in container)
                    DrawBlock(flow, child);

                break;
        }
    }

    private static string ExtractText(ContainerInline? inline)
    {
        var builder = new StringBuilder();
        AppendText(inline?.FirstChild, builder);
        return builder.ToString();
    }

    private static void AppendText(Inline? inline, StringBuilder builder)
    {
        for (var node = inline; node is not null; node = node.NextSibling)
        {
            switch (node)
            {
                case LiteralInline literal:
                    builder.Append(literal.Content.ToString());
                    break;
                case CodeInline code:
                    builder.Append(code.Content);
                    break;
                case LineBreakInline:
                    builder.Append(' ');
                    break;
                case ContainerInline container:
                    AppendText(container.FirstChild, builder);
                    break;
            }
        }
    }
}
