using FlowOS.Modules.Messenger.Application.Registry;
using FlowOS.Modules.Messenger.Infrastructure;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Infrastructure;

// #3864 — the catalogue is configuration, and configuration fails silently. These assert that the
// two faults which produce an undeliverable-but-valid-looking template stop the app at startup.
public sealed class MessengerTemplateOptionsValidatorTests
{
    private static ValidateOptionsResult Validate(MessengerTemplateOptions options) =>
        new MessengerTemplateOptionsValidator().Validate(name: null, options);

    private static MessengerTemplateOptions With(string key, string tag, params (string Locale, string Text)[] text) =>
        new()
        {
            Templates = new Dictionary<string, MessengerTemplateDefinitionOptions>
            {
                [key] = new()
                {
                    MessageTag = tag,
                    Text = text.ToDictionary(t => t.Locale, t => t.Text),
                },
            },
        };

    // Most environments do not use Messenger; failing their startup over an unused channel would be the
    // validator causing the outage it exists to prevent.
    [Fact]
    public void EmptyCatalogue_IsValid() =>
        Assert.True(Validate(new MessengerTemplateOptions()).Succeeded);

    [Fact]
    public void RecognisedTagWithEnglishCopy_IsValid() =>
        Assert.True(Validate(With("booking.confirmed", MessengerMessageTags.ConfirmedEventUpdate, ("en", "ok"))).Succeeded);

    [Theory]
    [InlineData("")]                        // the default — omitting MessageTag in JSON is not a syntax error
    [InlineData("CONFIRMED_EVENT_UPDATED")] // a plausible typo
    [InlineData("confirmed_event_update")]  // Meta matches exactly; lowercase is rejected there, so reject here
    public void UnrecognisedTag_FailsAndNamesTheKey(string tag)
    {
        var result = Validate(With("booking.confirmed", tag, ("en", "ok")));

        Assert.False(result.Succeeded);
        Assert.Contains("Messenger:Templates:booking.confirmed:MessageTag", result.FailureMessage);
    }

    [Fact]
    public void MissingEnglishCopy_Fails()
    {
        var result = Validate(With("booking.confirmed", MessengerMessageTags.ConfirmedEventUpdate, ("uk", "так")));

        Assert.False(result.Succeeded);
        Assert.Contains("no 'en' entry", result.FailureMessage);
    }

    [Fact]
    public void EveryFaultIsReported_NotJustTheFirst()
    {
        var options = new MessengerTemplateOptions
        {
            Templates = new Dictionary<string, MessengerTemplateDefinitionOptions>
            {
                ["a.first"] = new() { MessageTag = "NOPE", Text = new() { ["en"] = "ok" } },
                ["b.second"] = new() { MessageTag = MessengerMessageTags.AccountUpdate, Text = [] },
            },
        };

        var result = Validate(options);

        Assert.False(result.Succeeded);
        Assert.Contains("a.first", result.FailureMessage);
        Assert.Contains("b.second", result.FailureMessage);
    }
}
