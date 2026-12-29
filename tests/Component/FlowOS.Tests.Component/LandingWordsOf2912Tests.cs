// SPDX-License-Identifier: Apache-2.0
using System.Xml.Linq;
using Xunit;

namespace FlowOS.Tests.Component;

// #13754 — the table «Words of 29.12» of docs/ui/pages/index/spec.md, both languages, and the claims the landing may no longer make: a contact
// hidden until the student opens it, a trust question after every class, a data copy made by hand, a calendar date in an example.
public sealed class LandingWordsOf2912Tests
{
    [Theory]
    [InlineData("en", "Home.StudentBlock5Text", "Other students do not see your data. Only your teachers and the spaces where you attend see your phone and e-mail, and you can switch this off at any time. Mailings come only with consent.")]
    [InlineData("uk", "Home.StudentBlock5Text", "Інші учні не бачать ваших даних. Телефон і пошту бачать лише ваші викладачі й простори, де ви займаєтесь, і вимкнути це можна будь-коли. Розсилки приходять тільки за згодою.")]
    [InlineData("en", "Home.TeacherMockNote", "A student can hide their phone at any time.")]
    [InlineData("uk", "Home.TeacherMockNote", "Учень може приховати свій телефон будь-коли.")]
    [InlineData("en", "Home.Trust6Name", "Respect for privacy")]
    [InlineData("uk", "Home.Trust6Name", "Повага до приватного життя")]
    [InlineData("en", "Home.Trust6Text", "students do not see each other; only your teachers and spaces see your phone and e-mail; we do not sell data")]
    [InlineData("uk", "Home.Trust6Text", "учні не бачать один одного; телефон і пошту бачать лише ваші викладачі й простори; дані не продаємо")]
    [InlineData("en", "Home.FaqA6", "After a class we sometimes ask you privately whether your trust has changed. The record is kept with the class and cannot be deleted or changed.")]
    [InlineData("uk", "Home.FaqA6", "Після заняття ми іноді приватно питаємо, чи змінилася ваша довіра. Запис фіксується разом із заняттям, його неможливо видалити чи змінити.")]
    [InlineData("en", "Home.Trust7Text", "you download a copy of your data yourself; deletion — on request, within 30 days")]
    [InlineData("uk", "Home.Trust7Text", "копію даних завантажуєте самі; видалення — за запитом, до 30 днів")]
    [InlineData("en", "Home.Trust3Text.Limits", "on site — cash, terminal and monobank QR; online — monobank and LiqPay")]
    [InlineData("uk", "Home.Trust3Text.Limits", "на місці — готівка, термінал і QR monobank; онлайн — monobank і LiqPay")]
    [InlineData("en", "Home.Trust3Text", "on site — cash, terminal and monobank QR; online — monobank and LiqPay with Pro")]
    [InlineData("uk", "Home.Trust3Text", "на місці — готівка, термінал і QR monobank; онлайн — monobank і LiqPay з Pro")]
    [InlineData("en", "Home.StudentMockNote", "Membership: 5 of 8 left · 3 more weeks.")]
    [InlineData("uk", "Home.StudentMockNote", "Абонемент: лишилось 5 з 8 · ще 3 тижні.")]
    [InlineData("en", "Home.Step1Title", "Create or import your schedule")]
    [InlineData("uk", "Home.Step1Title", "Створіть або імпортуйте розклад")]
    [InlineData("en", "Home.Step1Body", "Describe your practice and fill the calendar with events.")]
    [InlineData("uk", "Home.Step1Body", "Опишіть свою практику та наповніть календар подіями.")]
    [InlineData("en", "Home.FaqA1", "No. Build your reputation by creating new events for your students.")]
    [InlineData("uk", "Home.FaqA1", "Ні. Будуйте репутацію, створюючи нові події для ваших учнів.")]
    [InlineData("en", "Home.FaqQ6", "What role does Trust play in the tool?")]
    [InlineData("uk", "Home.FaqQ6", "Яка роль Довіри в інструменті?")]
    public void Text_IsAsTheSpecTableSays(string culture, string key, string expected) => Assert.Equal(expected, Texts(culture)[key]);

    [Theory]
    [InlineData("en", "opened it")]
    [InlineData("en", "opens contact")]
    [InlineData("en", "after every class")]
    [InlineData("en", "export and deletion")]
    [InlineData("en", "until 2 November")]
    [InlineData("uk", "ви його відкрили")]
    [InlineData("uk", "контакт відкриває")]
    [InlineData("uk", "лише з його згоди")]
    [InlineData("uk", "Після кожного заняття ви можете приватно")]
    [InlineData("uk", "експорт і видалення")]
    [InlineData("uk", "до 2 листопада")]
    [InlineData("uk", "Люди — не товар")]
    public void NoLandingText_MakesAWithdrawnClaim(string culture, string claim)
    {
        var landing = Texts(culture).Where(t => t.Key.StartsWith("Home.", StringComparison.Ordinal)).ToList();

        Assert.True(landing.Count > 100, $"only {landing.Count} landing texts were read");
        Assert.DoesNotContain(landing, t => t.Value.Contains(claim, StringComparison.OrdinalIgnoreCase));
    }

    private static Dictionary<string, string> Texts(string culture)
    {
        var file = culture == "uk" ? "PublicResource.uk.resx" : "PublicResource.resx";
        var path = Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "..", "src", "Web", "FlowOS.Web.UI", "Resources", "Localization", file);
        return XDocument.Load(path).Root!.Elements("data").ToDictionary(d => (string)d.Attribute("name")!, d => d.Element("value")!.Value);
    }
}
