using System.Globalization;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Localization;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.Localization;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Component;

// #4681 — the language a worker-dispatched letter is written in. The dispatch workers run outside a request,
// so nothing has resolved a culture for them: every letter went out in whatever culture the host process
// defaulted to, which on a container carrying no LANG is the neutral (English) resx — while the Ukrainian
// copy sat in SharedResource.uk.resx, unselected.
//
// Every test here runs against the REAL catalogue and pins the ambient culture to en-US first, because that
// is the condition the defect needs: a fake localizer cannot tell a translated string from an untranslated
// one, and a test host that already happens to be Ukrainian would pass with the fix removed.
public sealed class NotificationCultureTests
{
    private const string TrialExpired = "platform.subscription.trial_expired";
    private const string UkrainianSubject = "Ваш пробний період завершився";
    private const string EnglishSubject = "Your trial ended";

    [Fact]
    public void EmailDispatch_RendersTheRecipientLanguage_NotTheHostProcessLanguage()
    {
        using var host = ProcessCulture("en-US");

        // The control, and the thing that makes the assertion below mean something: the SAME localizer,
        // outside the scope, still answers English. Without it a green here could be a test host that was
        // Ukrainian all along.
        Assert.Equal(EnglishSubject, RealLocalizer()[$"Email.{TrialExpired}.Subject"].Value);

        var (subject, body, _) = EmailNotificationDispatchWorker.Render(
            Notification(TrialExpired), RealResolver(), TestEmailLetterComposer.Create());

        Assert.Equal(UkrainianSubject, subject);
        Assert.Contains("пробний період", body);
    }

    [Fact]
    public void DigestDispatch_RendersTheRecipientLanguage_NotTheHostProcessLanguage()
    {
        using var host = ProcessCulture("en-US");

        var (_, body, _) = DigestDispatchWorker.Render(
            [Notification(TrialExpired)], RealResolver(), RealLocalizer(), TestEmailLetterComposer.Create());

        Assert.Contains(UkrainianSubject, body);
        Assert.DoesNotContain(EnglishSubject, body);
    }

    // The letter declares the language its copy is actually in (EmailLetterComposer.Language). Before the
    // scope existed the two could not agree: the copy resolved from the neutral resx while the attribute
    // was computed from the same thread culture that produced it.
    [Fact]
    public void ComposedLetter_DeclaresTheLanguageItsCopyIsActuallyIn()
    {
        using var host = ProcessCulture("en-US");

        var (_, _, html) = EmailNotificationDispatchWorker.Render(
            Notification(TrialExpired), RealResolver(), TestEmailLetterComposer.Create());

        Assert.NotNull(html);
        Assert.Contains("lang=\"uk\"", html);
    }

    // A worker thread is pooled: a culture left behind on it would follow whatever runs there next.
    [Fact]
    public void Scope_RestoresTheAmbientCulture()
    {
        using var host = ProcessCulture("en-US");

        using (NotificationCulture.Render())
            Assert.Equal("uk", CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);

        Assert.Equal("en-US", CultureInfo.CurrentUICulture.Name);
        Assert.Equal("en-US", CultureInfo.CurrentCulture.Name);
    }

    // The parameter is the seam a persisted per-user language (#1015) plugs into. A culture we ship no
    // catalogue for must not pin a letter to the neutral resx by the back door — it falls back to the
    // product default, exactly as UserSettingRequestCultureProvider ignores an unsupported claim.
    [Theory]
    [InlineData("en", "en")]
    [InlineData("uk", "uk")]
    [InlineData("de", "uk")]
    [InlineData(null, "uk")]
    public void Render_UsesTheRecipientCultureOnlyWhenItIsOneWeShip(string? recipientCulture, string expected)
    {
        using var host = ProcessCulture("en-US");

        using var scope = NotificationCulture.Render(recipientCulture);

        Assert.Equal(expected, CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
    }

    // A parameter VALUE is formatted at REQUEST time, in an outbox handler that has no request culture
    // either — so before #4681 it took the process's, and after the fix that would have left one English
    // string inside an otherwise Ukrainian letter (WaitlistPromoted's DeadlineAt, ChargeFailed's
    // NextChargeAt). Half-translated is a worse letter than the fully-English one this replaces.
    [Fact]
    public void ParameterValues_FormatInTheCultureTheLetterIsRenderedIn()
    {
        using var host = ProcessCulture("en-US");

        var deadline = new DateTimeOffset(2026, 9, 1, 14, 0, 0, TimeSpan.Zero)
            .ToString("d MMMM, HH:mm", NotificationCulture.Of());

        Assert.Equal("1 вересня, 14:00", deadline);
    }

    private static NotificationRequest Notification(string templateKey) =>
        NotificationRequest.Create(
            TenantId.New(), NotificationChannel.Email, templateKey, $"actor:{Guid.NewGuid()}", $"corr:{templateKey}",
            channelConfigured: true, duplicateRequest: false);

    private static EmailTemplateResolver RealResolver() =>
        new(RealLocalizer(), NullLogger<EmailTemplateResolver>.Instance);

    private static IStringLocalizer<SharedResource> RealLocalizer() =>
        new StringLocalizer<SharedResource>(new ResourceManagerStringLocalizerFactory(
            Options.Create(new LocalizationOptions { ResourcesPath = "Resources" }),
            NullLoggerFactory.Instance));

    private static ProcessCultureScope ProcessCulture(string culture) => new(new CultureInfo(culture));

    private readonly struct ProcessCultureScope : IDisposable
    {
        private readonly CultureInfo _previousCulture;
        private readonly CultureInfo _previousUICulture;

        internal ProcessCultureScope(CultureInfo culture)
        {
            _previousCulture = CultureInfo.CurrentCulture;
            _previousUICulture = CultureInfo.CurrentUICulture;
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;
        }

        public void Dispose()
        {
            CultureInfo.CurrentCulture = _previousCulture;
            CultureInfo.CurrentUICulture = _previousUICulture;
        }
    }
}
