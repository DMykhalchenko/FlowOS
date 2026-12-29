using FlowOS.Modules.Messenger.Application.Registry;
using FlowOS.Modules.Messenger.Infrastructure;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Infrastructure;

// #3864 — the catalogue is configuration, and configuration fails silently. These assert that
// a template which looks valid and cannot be delivered stops the app at startup.
public sealed class MessengerTemplateOptionsValidatorTests
{
    private static ValidateOptionsResult Validate(MessengerTemplateOptions options) =>
        new MessengerTemplateOptionsValidator().Validate(name: null, options);

    private static MessengerTemplateOptions With(string key, params (string Locale, string Text)[] text) =>
        new()
        {
            Templates = new Dictionary<string, MessengerTemplateDefinitionOptions>
            {
                [key] = new()
                {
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
    public void EnglishCopy_IsValid() =>
        Assert.True(Validate(With("booking.confirmed", ("en", "ok"))).Succeeded);

    [Fact]
    public void MissingEnglishCopy_Fails()
    {
        var result = Validate(With("booking.confirmed", ("uk", "так")));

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
                ["a.first"] = new() { Text = new() { ["uk"] = "так" } },
                ["b.second"] = new() { Text = [] },
            },
        };

        var result = Validate(options);

        Assert.False(result.Succeeded);
        Assert.Contains("a.first", result.FailureMessage);
        Assert.Contains("b.second", result.FailureMessage);
    }
}
