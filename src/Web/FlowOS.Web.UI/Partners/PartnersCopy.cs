// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Partners;

// #12823: the text of /partners, the owner's copy of 2026-12-14 verbatim (boards Partners, PartnersPhone). The page is Ukrainian only (not in
// PublicLanguage.EnglishPaths), so it is not a resource pair. Change a word here only with the owner's: these are the terms of a paid role.
internal static class PartnersCopy
{
    public const string Title = "Партнерам";

    public const string Intro = "Партнер FlowOS допомагає людям організовувати заняття й події, які тримаються на довірі. Він слухає тих, з ким працює, розуміє, що їм потрібно, і приносить це в продукт.";
    public const string Pilot = "Зараз триває пілот: до п'яти партнерів у Києві, 12 тижнів.";

    public const string RolesTitle = "Дві ролі й частки";
    public const string MeaningLabel = "Що це означає";
    public const string ShareLabel = "Ваша частка";

    public static readonly IReadOnlyList<PartnerRole> Roles =
    [
        new("Порадив", "Ви привели викладача чи простір, і він це підтвердив", "20% його підписки перші 12 місяців"),
        new("Супроводжує", "Ви привели, налаштували й лишаєтеся першим, до кого клієнт звертається", "50% його підписки перші 12 місяців, далі 20%, поки супроводжуєте"),
    ];

    public const string ShareBase = "Частку рахуємо від суми, яку клієнт справді сплатив за Pro. Ціна для клієнта від цього не змінюється.";
    public const string WithoutPro = "Викладач без Pro теж важливий. Якщо за перші 8 тижнів він провів щонайменше 4 заняття, на які самі записалися 3 різні учні, і двоє з них прийшли знову, ви отримуєте 300 ₴ разово.";
    public const string WithoutProSpace = "Простір без Pro так само. Якщо за перші 8 тижнів у ньому щонайменше двоє різних викладачів орендували не менше 4 годин, ви отримуєте 300 ₴ разово. У пілоті виплат за викладачів і за простори разом до 15 на всіх партнерів.";

    public const string ClientTitle = "Що бачить клієнт";
    public const string ClientConfirms = "Клієнт сам підтверджує, що прийшов через вас. Разом із підтвердженням він бачить, скільки ви отримуєте:";
    public const string ClientQuote = "«Ваш партнер отримує від FlowOS 20% вашої підписки. Ваша ціна від цього не змінюється.»";
    public const string ClientAfterQuote = "Для супроводу в цьому реченні стоїть ваш фактичний відсоток. У пілоті клієнт отримує цей текст від нас повідомленням. Змінити або зняти партнера клієнт може будь-коли.";

    public const string OwnWorkTitle = "Власна робота";
    public const string OwnWork = "Налаштування, дизайн, фото й тексти ви робите для клієнта за власною ціною й домовляєтеся про оплату напряму. FlowOS із цієї роботи нічого не бере.";
    public const string Name = "Поки ви берете участь, поруч зі своїм ім'ям можна писати «партнер FlowOS». У назві вашої послуги чи продукту імені FlowOS бути не повинно.";

    public const string TermsTitle = "Умови участі";

    public static readonly IReadOnlyList<string> Terms =
    [
        "Вам від 18 років. Гроші ми виплачуємо партнерам із ФОП. Якщо ФОП немає, ви можете спрямувати свою частку у фонд, який оберете, а переказ зробимо ми.",
        "Розрахунок раз на місяць, виплата від 500 ₴.",
        "Частка рахується з першої успішної оплати клієнта, пробний період не рахується. Якщо клієнт повернув гроші, частку за цей період віднімаємо з наступної виплати.",
        "Ви отримуєте лише за власних клієнтів. Відсотка з партнерів, яких привели ви, немає.",
        "Після перших 12 місяців 20% тривають, поки клієнт тримає вас своїм партнером і за останні 90 днів ви щось для нього зробили.",
        "Учнів і контакти клієнта ви не використовуєте для власної реклами. Коли ви припиняєте участь, ваш доступ закривається, а все створене лишається у клієнта.",
        "Запити клієнтів ви приносите в одному форматі: хто, яка ситуація, що заважає. Кожен запит отримує відповідь і статус. Раз на два тижні партнери зустрічаються й розбирають їх разом.",
    ];

    public const string ExampleTitle = "Приклад розрахунку";
    public const string ExampleWho = "Ви запустили й супроводжуєте 3 студії і 5 викладачів з Pro. Частка за місяць у перший рік:";
    public const string ExampleSum = "3 × 750 ₴ + 5 × 250 ₴ = 3 500 ₴.";
    public const string ExampleNote = "Свою роботу для них ви оплачуєте з клієнтом напряму, FlowOS з неї нічого не бере. Це приклад розрахунку, а не обіцянка доходу.";

    public const string NextTitle = "Що далі";
    public const string NextPilot = "Пілот, 12 тижнів. Облік ведемо вручну, звіт і розрахунок щомісяця.";
    public const string NextSection = "Розділ партнера у FlowOS. З'явиться після пілоту, якщо щонайменше двоє партнерів матимуть хоча б по двоє клієнтів, які сплатили другий місяць.";
    public const string NextCoreBefore = "Внесок у відкрите ядро. ";
    public const string NextCoreLink = "Код FlowOS";
    public const string NextCoreAfter = " відкритий під Apache-2.0 уже зараз. Ваші прийняті зміни зараховуються на шляху до місця представника співавторів серед власників конституції FlowOS.";
    public const string RepositoryUrl = "https://github.com/DMykhalchenko/FlowOS";

    // #13019, boards PR #13023: the way into the developer console.
    public const string DeveloperConsole = "Кабінет розробника";

    public const string JoinBefore = "Щоб долучитися, напишіть на ";
    public const string JoinEmail = "contacts@flowos.in.ua";
    public const string JoinAfter = ": чим ви займаєтеся і кого з викладачів чи просторів знаєте.";
}

internal sealed record PartnerRole(string Name, string Meaning, string Share);
