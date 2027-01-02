// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.App.DeepLinks;

// Where the page an event leads to opens (#13850): the class and the question about a finished one (#13864) in the app, as a sheet over the list; every other page of the product on the web, until the app has it.
public static class ShellTarget
{
    private const string Messages = "/me/messages";
    private const string Conversation = Messages + "/c/";
    private const string Settings = "/settings";
    private const string Plans = "/me/plans";
    private const string Feedback = "/me/feedback";
    private const string Classes = "/classes";
    private const string Help = "/help";

    // The pages the app draws: its own (the @page lines of Components/Pages) and «Повідомлення» (#13892) and «Мої абонементи» (#13905) of the shared library, which have no layout of their own. The router also finds the library's other pages, but those are drawn in the web's layout, whose services the app does not have: the view stopped answering (#13832).
    private static readonly HashSet<string> s_drawn = new(StringComparer.OrdinalIgnoreCase) { "", "/me/feed", "/me/notifications", "/calendar", Practitioners, Classes, "/me/payments", Plans, "/me/teachers", "/me/settings/disciplines", "/me/requests", "/me/whats-new", Feedback, Messages, "/me/memberships", Help, "/not-found" };

    // «Налаштування» (#13890): the list and the categories the app has; any other category, and the settings of a place, are the web's.
    private static readonly HashSet<string> s_settings = new(StringComparer.OrdinalIgnoreCase) { "", "?active=profile", "?active=notifications", "?active=security", "?active=privacy" };

    // The page of a teacher (#13988). Of what the site opens over it from the address the app has the plans sold as a gift (#14051) and the learning plans (#14065); the way back from a sign-in, which starts a plan by itself, is the web's.
    private const string Teacher = "/p/";
    private static readonly HashSet<string> s_overTeacher = new(StringComparer.OrdinalIgnoreCase) { "start", "follow", "book" };
    private static readonly HashSet<string> s_sheetsOfTeacher = new(StringComparer.OrdinalIgnoreCase) { "gifts", "learning" };

    // The page of a space (#13999) with its own sheets, the request to a teacher (#14074) and the learning plans (#14065) among them; the way back from a sign-in is the web's, and what lies under it has its own rules below.
    private const string Space = "/s/";
    private const string Booking = "book";
    private static readonly HashSet<string> s_overSpace = new(StringComparer.OrdinalIgnoreCase) { "start", "handoff" };
    private static readonly HashSet<string> s_sheetsOfSpace = new(StringComparer.OrdinalIgnoreCase) { "sched", "plans", "about", "cond", "halls", "teachers", "pages", "propose", "learning" };

    // Buying a plan of a space for oneself (#14003) or as a gift (#14033). A purchase the payment names on its way back is the web's.
    private static readonly HashSet<string> s_overPurchase = new(StringComparer.OrdinalIgnoreCase) { "purchase" };

    private const string Practitioners = "/practitioners";

    private static readonly string[] s_counterparts = ["?with=", "?space="];

    // The page of the web → what holds the same sheet open over the list.
    private static readonly (string Path, string Sheet)[] s_sheets = [("/me/event/", "event"), ("/me/close/", "close")];

    /// <summary>Whether the app has the page of this address; any other page of the product is the web's. The query counts: of the conversations that do not exist yet the app starts the person's own: with «Підтримка FlowOS», with a person or with a space (#13941).</summary>
    public static bool Draws(string address)
    {
        var path = PathOf(address);
        if (s_drawn.Contains(path))
            return !IsFeedOfTheWeb(address);

        if (path.Equals(Settings, StringComparison.OrdinalIgnoreCase))
            return s_settings.Contains(address[path.Length..].TrimStart('/').Split('#')[0]);

        if (IsClasses(path))
            return true;

        if (IsTeacher(address))
            return Query(address).Select(p => p.Split('=', 2)).All(p => p[0].Equals("sheet", StringComparison.OrdinalIgnoreCase) ? p.Length > 1 && s_sheetsOfTeacher.Contains(p[1]) : !s_overTeacher.Contains(p[0]));

        if (IsSpace(address))
            return Query(address).Select(p => p.Split('=', 2)).All(p => p[0].Equals("sheet", StringComparison.OrdinalIgnoreCase) ? p.Length > 1 && s_sheetsOfSpace.Contains(p[1]) : !s_overSpace.Contains(p[0]));

        if (IsGiftOfTeacher(address))
            return true;

        if (IsPurchase(address))
            return !Query(address).Any(p => s_overPurchase.Contains(p.Split('=')[0]));

        if (IsSpaceClasses(address) || IsShop(address) || IsGift(address) || IsInvite(address) || IsMembershipInvite(address) || IsSeek(address) || IsHelp(address) || IsWritten(address))
            return true;

        if (!IsConversation(path))
            return false;

        return Guid.TryParse(path[Conversation.Length..], out _)
            || (path.Equals(Conversation + "new", StringComparison.OrdinalIgnoreCase) && StartsAsThePerson(address[path.Length..].TrimStart('/').Split('#')[0]));
    }

    // A city, a group of classes in it and a district (#13990). Whether such a page exists the page itself says.
    private static bool IsClasses(string path) =>
        path.StartsWith(Classes + "/", StringComparison.OrdinalIgnoreCase) && path[(Classes.Length + 1)..].Split('/') is { Length: <= 3 } names && names.All(n => n.Length > 0);

    // One parameter and no other: `as` writes for a space, `card` attaches a teacher's profile, and no parameter at all is the space's picker — those are the web's.
    private static bool StartsAsThePerson(string query) =>
        query is "?support=1"
        || s_counterparts.Any(name => query.StartsWith(name, StringComparison.OrdinalIgnoreCase) && Guid.TryParse(query[name.Length..], out _));

    // «Актуальне» is the one cell of the feed the app has, and it has no search: every other cell and what a search found are the web's page (#13900).
    private static bool IsFeedOfTheWeb(string address) =>
        PathOf(address).Equals("/me/feed", StringComparison.OrdinalIgnoreCase)
        && address.Split('#')[0].Split('?', 2) is [_, var query]
        && query.Split('&').Any(p => p.StartsWith("q=", StringComparison.OrdinalIgnoreCase)
            || (p.StartsWith("group=", StringComparison.OrdinalIgnoreCase) && !p.Equals("group=actual", StringComparison.OrdinalIgnoreCase)));

    /// <summary>The address is of the page of a teacher, which is the whole screen: a photo with its own «‹» (board PublicProfileBack). What lies under it (`/p/{slug}/pages/…`) is not.</summary>
    public static bool IsTeacher(string address) => IsPageOf(Teacher, address);

    /// <summary>The address is of the front door of a space, the whole screen like the page of a teacher (board SpacePublicBack).</summary>
    public static bool IsSpace(string address) => IsPageOf(Space, address);

    private static bool IsPageOf(string root, string address) =>
        PathOf(address) is var path && path.StartsWith(root, StringComparison.OrdinalIgnoreCase) && path.Length > root.Length && path.IndexOf('/', root.Length) < 0;

    /// <summary>The address is of buying a plan of a space: a step of its own with «‹ Назад» and no head or dock of the app (board BuyPlan).</summary>
    public static bool IsPurchase(string address) => IsPlanOf(Space, address);

    /// <summary>The address is of a teacher's plan as a gift (#14051): the same step (board TeacherBuyPlanGift).</summary>
    public static bool IsGiftOfTeacher(string address) => IsPlanOf(Teacher, address);

    private static bool IsPlanOf(string root, string address) =>
        PathOf(address) is var path && path.StartsWith(root, StringComparison.OrdinalIgnoreCase)
        && path[root.Length..].Split('/') is [{ Length: > 0 }, var step, var plan] && step.Equals("buy", StringComparison.OrdinalIgnoreCase) && Guid.TryParse(plan, out _);

    /// <summary>The address is of the shop of a space (#14019): the whole screen with its own «‹» (board SpaceShop).</summary>
    public static bool IsShop(string address) => IsUnderSpace("shop", address);

    /// <summary>The address is of the full schedule of a space (#14047): the whole screen with its own «‹» (board SpaceClassesBack).</summary>
    public static bool IsSpaceClasses(string address) => IsUnderSpace("classes", address);

    private static bool IsUnderSpace(string page, string address) =>
        PathOf(address) is var path && path.StartsWith(Space, StringComparison.OrdinalIgnoreCase)
        && path[Space.Length..].Split('/') is [{ Length: > 0 }, var last] && last.Equals(page, StringComparison.OrdinalIgnoreCase);

    /// <summary>A gift, a plan given as one and the link of a request are mostly opened by somebody new, and the sign-in of the app does not come back to a link: for a signed-out person the site's page keeps either through its own sign-in (boards GiftRedeemSignIn, TeacherBuyPlanGift, SeekFormGuestSheet).
    /// The help and the pages teachers and spaces write are public on the site, and the app reads them as the person, so a signed-out one is shown the site's (#14041, #14059).</summary>
    public static bool DrawsFor(bool signedIn, string address) => Draws(address) && (signedIn || !(IsGift(address) || IsInvite(address) || IsMembershipInvite(address) || IsGiftOfTeacher(address) || IsSeek(address) || IsHelp(address) || IsWritten(address)));

    /// <summary>The address is of the form «Шукаю» (#14038): of a space, of a teacher or of nobody. A public page, so it has the head of the public site (boards SeekForm, SeekFormTeacher, SeekFormGeneral).</summary>
    public static bool IsSeek(string address) => PathOf(address).Split('/') switch
    {
        ["", var last] => IsSeekSegment(last),
        ["", "s" or "p", { Length: > 0 }, var last] => IsSeekSegment(last),
        _ => false,
    };

    /// <summary>Where «‹» of the form leads when nothing of the app is behind it: to the page of the space or the teacher, or to «Актуальне».</summary>
    public static string AboveSeek(string address) => PathOf(address).Split('/') is ["", var of, var slug, _] ? $"/{of}/{slug}" : "/me/feed";

    private static bool IsSeekSegment(string segment) => Uri.UnescapeDataString(segment).Equals("шукаю", StringComparison.OrdinalIgnoreCase);

    /// <summary>The address is of the help, the list or an article: a reading page with its own «‹» and no head or dock of the app (boards HelpIndex, HelpArticle).</summary>
    public static bool IsHelp(string address) => PathOf(address).Equals(Help, StringComparison.OrdinalIgnoreCase) || IsPageOf(Help + "/", address);

    /// <summary>The address is of a page a teacher or a space wrote (#14059): a reading page like an article of the help (board ContentPage).</summary>
    public static bool IsWritten(string address) => PathOf(address).Split('/') switch
    {
        ["", var root, { Length: > 0 }, var pages, { Length: > 0 }] => root.Equals("p", StringComparison.OrdinalIgnoreCase) && pages.Equals("pages", StringComparison.OrdinalIgnoreCase),
        ["", var root, { Length: > 0 }, { Length: > 0 }] => root.Equals("pages", StringComparison.OrdinalIgnoreCase),
        _ => false,
    };

    /// <summary>The address is of activating a gift by its link (#14024): a step of its own, like buying a plan (boards GiftRedeem*).</summary>
    public static bool IsGift(string address) => IsPageOf("/gift/", address);

    /// <summary>The address is of an invitation by its link (#14077): a step of its own, like activating a gift (board Invite).</summary>
    public static bool IsInvite(string address) => IsPageOf("/invite/", address);

    /// <summary>The address is of joining a shared membership by its link (#14072): a step of its own, like activating a gift (board MembershipJoin).</summary>
    public static bool IsMembershipInvite(string address) => IsPageOf("/m/", address);

    private static string[] Query(string address) => address.Split('#')[0].Split('?', 2) is [_, var query] ? query.Split('&') : [];

    /// <summary>The address is of the public catalogue, which has the head of the public site and no dock of the app (D52-S7).</summary>
    public static bool IsCatalogue(string address) =>
        PathOf(address) is var path && (path.Equals(Practitioners, StringComparison.OrdinalIgnoreCase) || path.Equals(Classes, StringComparison.OrdinalIgnoreCase) || IsClasses(path));

    /// <summary>The address is of one conversation: on a phone it is the whole screen.</summary>
    public static bool IsConversation(string address) => PathOf(address).StartsWith(Conversation, StringComparison.OrdinalIgnoreCase);

    public static bool IsMessages(string address) => IsConversation(address) || IsMessagesList(address);

    public static bool IsMessagesList(string address) => PathOf(address).Equals(Messages, StringComparison.OrdinalIgnoreCase);

    /// <summary>The address is of the sent screen of a report about FlowOS, which has a head of its own (board FeedbackSent).</summary>
    public static bool IsFeedbackSent(string address) =>
        PathOf(address).Equals(Feedback, StringComparison.OrdinalIgnoreCase)
        && address.Split('#')[0].Split('?', 2) is [_, var query]
        && query.Split('&').Contains("done=1", StringComparer.Ordinal);

    private static string PathOf(string address) => address.Split('?', '#')[0].TrimEnd('/');

    /// <summary>The address inside the app of a page the web has at another one, or null.</summary>
    public static string? InApp(string href)
    {
        var page = PathOf(href);
        foreach (var (path, sheet) in s_sheets)
        {
            if (page.StartsWith(path, StringComparison.OrdinalIgnoreCase) && Guid.TryParse(page[path.Length..], out var id))
                return $"/me/feed?{sheet}={id}";
        }

        return BookingOf(href) ?? PlanOf(href);
    }

    /// <summary>The same for the person the app has: the class of a teacher with no space, which the site books on a page of its own (#14071), opens in the app only for a signed-in one. A guest books it on the site with a phone and a code.</summary>
    public static string? InApp(bool signedIn, string href) =>
        InApp(href) ?? (signedIn && PathOf(href).Split('/') is ["", "events", var of, Booking] && Guid.TryParse(of, out var slot) ? $"/me/feed?event={slot}" : null);

    // The web books a class over the page of a teacher (`?book=`) and of a space (`/s/{slug}/book/{class}`); the app opens the class there.
    private static string? BookingOf(string href) =>
        PathOf(href).Split('/') is ["", "s", { Length: > 0 } space, Booking, var of] && Guid.TryParse(of, out var held) ? $"{Space}{space}?event={held}"
        : IsTeacher(href) && Query(href).FirstOrDefault(p => p.StartsWith("book=", StringComparison.OrdinalIgnoreCase)) is { } booked && Guid.TryParse(booked[5..], out var slot)
            ? $"{PathOf(href)}?event={slot}"
            : null;

    // The web opens a plan in the cell «Навчання» of the feed; the app has the cell's plans as a page of their own (#13921).
    private static string? PlanOf(string href)
    {
        if (!PathOf(href).Equals("/me/feed", StringComparison.OrdinalIgnoreCase) || href.Split('#')[0].Split('?', 2) is not [_, var query])
            return null;

        var asked = query.Split('&');
        if (!asked.Contains("group=enrollments", StringComparer.OrdinalIgnoreCase) || asked.Any(p => p.StartsWith("q=", StringComparison.OrdinalIgnoreCase)))
            return null;

        var item = asked.FirstOrDefault(p => p.StartsWith("item=", StringComparison.OrdinalIgnoreCase));
        return Guid.TryParse(item?[5..], out var plan) ? $"{Plans}?plan={plan}" : Plans;
    }
}
