// SPDX-License-Identifier: Apache-2.0
using System.Text;
using FlowOS.Web.Help;

namespace FlowOS.Web.SEO;

/// <summary>
/// The body of <c>/llms.txt</c>: a short Ukrainian map of what an AI agent may read about the product
/// (owner ruling 2026-11-09, visibility baseline §6.2). It is built from the sitemap's own sources — the
/// advertised static routes and the help articles — and a route that is not advertised there is not
/// listed here, so "every URL is also in the sitemap" holds by construction and
/// <c>LlmsTxtGuardTests</c> proves it. It names no person and no space: those live under <c>/p/</c> and
/// <c>/s/</c>, which this file never links.
/// </summary>
internal static class LlmsTxtBuilder
{
    private sealed record Entry(string Route, string Title, string Description);

    private static readonly Entry[] Product =
    [
        new("/", "FlowOS", "Платформа для викладачів, студій і тих, хто на них записується: розклад, запис, оплата, залишки абонементів."),
        new("/pricing", "Тарифи", "Скільки коштує FlowOS для викладача й студії."),
        new("/bring-flowos", "Привести FlowOS у свою студію", "Як студія чи викладач починає користуватися FlowOS."),
        new("/contacts", "Контакти", "Як звʼязатися з командою FlowOS."),
    ];

    private static readonly Entry[] Catalogue =
    [
        new("/practitioners", "Каталог викладачів і студій", "Де знайти викладача чи простір за напрямом і містом."),
    ];

    private static readonly Entry[] Legal =
    [
        new("/privacy", "Політика конфіденційності", "Які дані збирає FlowOS і як із ними поводиться."),
        new("/terms", "Умови користування", "Правила користування сервісом."),
        new("/offer", "Публічна оферта", "Договір-оферта на послуги FlowOS."),
        new("/refund-policy", "Правила повернення коштів", "Коли й як повертаються кошти."),
    ];

    internal static string Build(string baseUrl, IReadOnlyList<HelpArticle> articles)
    {
        var advertised = SitemapPolicy.AdvertisedStaticRoutes.ToHashSet(StringComparer.Ordinal);
        var sb = new StringBuilder();
        sb.Append("# FlowOS\n\n");
        sb.Append("> FlowOS — платформа для стабільної взаємодії між людьми: викладачі, студії та учні мають розклад, запис, оплату й репутацію в одному місці. Нижче — публічні сторінки, які можна читати.\n");

        Section(sb, baseUrl, advertised, "Продукт", Product);
        Section(sb, baseUrl, advertised, "Каталог", Catalogue);

        if (advertised.Contains("/help") && articles.Count > 0)
        {
            sb.Append("\n## Довідка\n\n");
            sb.Append("- [Довідка FlowOS](").Append(baseUrl).Append("/help): як записатися, оплатити, створити заняття, здати зал.\n");
            foreach (var article in articles)
                sb.Append("- [").Append(OneLine(article.Title)).Append("](").Append(baseUrl).Append("/help/").Append(article.Slug).Append(')')
                    .Append(": ").Append(OneLine(article.Steps.Count > 0 ? article.Steps[0].Text : article.Title)).Append('\n');
        }

        Section(sb, baseUrl, advertised, "Правові документи", Legal);
        return sb.ToString();
    }

    private static void Section(StringBuilder sb, string baseUrl, HashSet<string> advertised, string heading, Entry[] entries)
    {
        var listed = entries.Where(e => advertised.Contains(e.Route)).ToArray();
        if (listed.Length == 0)
            return;

        sb.Append("\n## ").Append(heading).Append("\n\n");
        foreach (var e in listed)
            sb.Append("- [").Append(e.Title).Append("](").Append(baseUrl).Append(e.Route == "/" ? string.Empty : e.Route).Append("): ").Append(e.Description).Append('\n');
    }

    private static string OneLine(string text) =>
        string.Join(' ', text.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));
}
