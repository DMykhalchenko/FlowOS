using FlowOS.BuildingBlocks.Application.Errors;
using Xunit;

namespace FlowOS.Tests.Unit.BuildingBlocks.Application;

public sealed class DomainErrorLocalizerTests
{
    // #2708 — the test that names the whole defect. This code has had a finished, translated sentence in
    // the localizer for a long time, while /admin/settings DIED instead of showing it: the surface caught
    // two codes by name and this was the third. The message was never missing. It was never connected.
    [Fact]
    public void TryLocalize_TheCodeThatKilledTheSettingsPage_HasAlwaysHadASentence()
    {
        Assert.True(DomainErrorLocalizer.TryLocalize("tenant.invalid_telephone", out var message, "uk"));
        Assert.False(string.IsNullOrWhiteSpace(message));
    }

    // A code with no sentence must say so, rather than hand the caller «Error: some.code» to put in front
    // of a person. A raw error code is a technical value, and those never reach the UI (AGENTS.md).
    [Fact]
    public void TryLocalize_UnknownCode_ReportsFalse_RatherThanReturningTheRawCode()
    {
        Assert.False(DomainErrorLocalizer.TryLocalize("some.code_nobody_translated", out var message));
        Assert.Equal(string.Empty, message);

        // Localize answers the general sentence, never the code; TryLocalize is for a caller with a better fallback of its own.
        Assert.DoesNotContain("some.code_nobody_translated", DomainErrorLocalizer.Localize("some.code_nobody_translated"));
    }

    [Fact]
    public void Localize_CodeWithoutText_HandsTheCodeToTheLog_AndAProseMessageDoesNot()
    {
        var heard = new List<string>();
        var before = DomainErrorLocalizer.MissingText;
        DomainErrorLocalizer.MissingText = heard.Add;
        try
        {
            DomainErrorLocalizer.Localize("some.code_nobody_translated");
            DomainErrorLocalizer.Localize("Object reference not set to an instance of an object.");
        }
        finally
        {
            DomainErrorLocalizer.MissingText = before;
        }

        Assert.Contains("some.code_nobody_translated", heard);
        Assert.DoesNotContain(heard, message => message.Contains(' '));
    }

    [Theory]
    [InlineData("tenant.invalid_telephone", true)]
    [InlineData("booking.class_is_full", true)]
    [InlineData("A second operation was started on this context instance", false)]
    [InlineData("Object reference not set to an instance of an object.", false)]
    [InlineData("", false)]
    public void IsDomainErrorCode_TellsARejectionFromABug(string message, bool expected)
    {
        // The distinction the whole guard rests on: a dot-namespaced key is the domain saying «no», and a
        // prose message is the runtime saying «something broke». The first is a rejection to show a person;
        // the second is a bug that must keep bubbling — dressing it as a rejection would hide it.
        Assert.Equal(expected, DomainErrorLocalizer.IsDomainErrorCode(message));
    }

    // #7759 — cancelling or moving a class that has started threw `schedule.slot_already_started`, which had no
    // sentence, so a host saw «Error: schedule.slot_already_started».
    [Theory]
    [InlineData("uk")]
    [InlineData("en")]
    public void SlotAlreadyStarted_HasASentence_InBothLanguages(string culture)
    {
        Assert.True(DomainErrorLocalizer.TryLocalize("schedule.slot_already_started", out var message, culture));
        Assert.False(string.IsNullOrWhiteSpace(message));
        Assert.DoesNotContain("schedule.", message);
    }
}
