using FlowOS.Web.Localization;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// #5502 — the headline used to be a static «Хтось»/"Someone" label with no substitution step at all
// (INotificationLabelResolver.Label took no parameters), so a host's own notification card never said
// who booked, even though the value was already sitting in NotificationRequest.Parameters. Exercised the
// same way EmailTemplateResolverTests exercises the email leg: present substitutes, absent (or the "—"
// unknown-sender sentinel) degrades to the static label, never a raw {Token}.
public sealed class NotificationLabelResolverTests
{
    [Fact]
    public void Label_BookingHostNotified_ParametersPresent_NamesTheBooker()
    {
        var resolver = new NotificationLabelResolver(new FakeSharedLocalizer(), new FakeAdminLocalizer());

        var label = resolver.Label(
            "booking.host_notified",
            new Dictionary<string, string> { ["Name"] = "Olena", ["ClassName"] = "Yoga" });

        Assert.Equal("Olena booked a spot in Yoga", label);
    }

    [Fact]
    public void Label_BookingHostNotified_MissingRequiredParameter_DegradesToTheGenericLabel()
    {
        var resolver = new NotificationLabelResolver(new FakeSharedLocalizer(), new FakeAdminLocalizer());

        var label = resolver.Label("booking.host_notified", new Dictionary<string, string> { ["Name"] = "Olena" });

        Assert.Equal("Someone booked your class", label);
        Assert.DoesNotContain('{', label);
    }

    [Fact]
    public void Label_BookingHostNotified_NoParameters_DegradesToTheGenericLabel()
    {
        var resolver = new NotificationLabelResolver(new FakeSharedLocalizer(), new FakeAdminLocalizer());

        Assert.Equal("Someone booked your class", resolver.Label("booking.host_notified"));
    }

    [Fact]
    public void Label_UnparameterizedKey_IgnoresSuppliedParameters()
    {
        var resolver = new NotificationLabelResolver(new FakeSharedLocalizer(), new FakeAdminLocalizer());

        var withoutParams = resolver.Label("collaboration.invited");
        var withParams = resolver.Label("collaboration.invited", new Dictionary<string, string> { ["Name"] = "Olena" });

        Assert.Equal(withoutParams, withParams);
    }

    // #5729 — BookingConfirmedNotificationHandler has carried ClassName/When since #5599; this resolver
    // never listed the key, so the in-app card stayed the static "Бронювання підтверджено" and the
    // class/time it already had went unread (the same failure class #5502's header describes).
    [Fact]
    public void Label_BookingConfirmed_ParametersPresent_NamesTheClassAndTime()
    {
        var resolver = new NotificationLabelResolver(new FakeSharedLocalizer(), new FakeAdminLocalizer());

        var label = resolver.Label(
            "booking.confirmed",
            new Dictionary<string, string> { ["ClassName"] = "Yoga", ["When"] = "1 жовтня, 19:00" });

        Assert.Equal("Yoga · 1 жовтня, 19:00", label);
    }

    [Fact]
    public void Label_BookingConfirmed_MissingRequiredParameter_DegradesToTheGenericLabel()
    {
        var resolver = new NotificationLabelResolver(new FakeSharedLocalizer(), new FakeAdminLocalizer());

        var label = resolver.Label("booking.confirmed", new Dictionary<string, string> { ["ClassName"] = "Yoga" });

        Assert.Equal("Booking confirmed", label);
        Assert.DoesNotContain('{', label);
    }

    [Fact]
    public void Label_BookingConfirmed_NoParameters_DegradesToTheGenericLabel()
    {
        var resolver = new NotificationLabelResolver(new FakeSharedLocalizer(), new FakeAdminLocalizer());

        Assert.Equal("Booking confirmed", resolver.Label("booking.confirmed"));
    }

    // The one caller (FeedbackSubmissionNotificationHandler) that writes "—" for an unknown sender rather
    // than omitting the key at all — for the structured email details block that is fine ("Name: —"), but
    // a templated SENTENCE must never render "— sent feedback".
    [Fact]
    public void Label_FeedbackSubmissionCaptured_UnknownSenderSentinel_DegradesToTheGenericLabel()
    {
        var resolver = new NotificationLabelResolver(new FakeSharedLocalizer(), new FakeAdminLocalizer());

        var label = resolver.Label(
            "platform.feedback_submission_captured", new Dictionary<string, string> { ["Name"] = "—" });

        Assert.Equal("Someone sent feedback through the public form", label);
    }

    [Fact]
    public void Label_FeedbackSubmissionCaptured_KnownSender_NamesThem()
    {
        var resolver = new NotificationLabelResolver(new FakeSharedLocalizer(), new FakeAdminLocalizer());

        var label = resolver.Label(
            "platform.feedback_submission_captured", new Dictionary<string, string> { ["Name"] = "Olena" });

        Assert.Equal("Olena sent feedback through the public form", label);
    }

    [Fact]
    public void Label_UnmappedKey_DegradesToTheGenericTitle_NeverTheRawKey()
    {
        var resolver = new NotificationLabelResolver(new FakeSharedLocalizer(), new FakeAdminLocalizer());

        Assert.Equal("Notifications", resolver.Label("some.invented.key"));
    }

    private sealed class FakeSharedLocalizer : IStringLocalizer<SharedResource>
    {
        private static readonly Dictionary<string, string> Strings = new()
        {
            ["Notifications.GenericTitle"] = "Notifications",
            ["Notifications.Type.BookingHostNotified"] = "Someone booked your class",
            ["Notifications.Type.BookingHostNotified.Templated"] = "{Name} booked a spot in {ClassName}",
            ["Notifications.Type.FeedbackSubmissionCaptured"] = "Someone sent feedback through the public form",
            ["Notifications.Type.FeedbackSubmissionCaptured.Templated"] = "{Name} sent feedback through the public form",
            ["Notifications.Type.BookingConfirmed"] = "Booking confirmed",
            ["Notifications.Type.BookingConfirmed.Templated"] = "{ClassName} · {When}",
        };

        public LocalizedString this[string name] =>
            Strings.TryGetValue(name, out var value) ? new(name, value) : new(name, name, resourceNotFound: true);

        public LocalizedString this[string name, params object[] arguments] => this[name];

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }

    private sealed class FakeAdminLocalizer : IStringLocalizer<AdminResource>
    {
        public LocalizedString this[string name] => new(name, name, resourceNotFound: true);

        public LocalizedString this[string name, params object[] arguments] => this[name];

        public IEnumerable<LocalizedString> GetAllStrings(bool includeParentCultures) => [];
    }
}
