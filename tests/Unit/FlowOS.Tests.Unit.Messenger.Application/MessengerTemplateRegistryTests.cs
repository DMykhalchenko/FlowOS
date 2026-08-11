using FlowOS.Modules.Messenger.Application.Registry;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Application;

// #3890 — the one Messenger template that carries named placeholders (booking.host_notified — the only
// "host" leg that reaches Messenger; the cancellation and payment legs dispatch to Email + Telegram only).
public sealed class MessengerTemplateRegistryTests
{
    private static MessengerTemplateRegistry Registry() => new(
        new MessengerTemplateOptions
        {
            Templates = new()
            {
                ["booking.host_notified"] = new MessengerTemplateDefinitionOptions
                {
                    MessageTag = "CONFIRMED_EVENT_UPDATE",
                    Text = new() { ["en"] = "New booking for your class." },
                    ParameterizedText = new() { ["en"] = "New booking for {ClassName} from {Name}." },
                },
                ["booking.confirmed"] = new MessengerTemplateDefinitionOptions
                {
                    MessageTag = "CONFIRMED_EVENT_UPDATE",
                    Text = new() { ["en"] = "Your booking is confirmed!" },
                },
            },
        },
        NullLogger<MessengerTemplateRegistry>.Instance);

    [Fact]
    public void Resolve_ParametersPresent_SubstitutesPlaceholders()
    {
        var template = Registry().Resolve(
            "booking.host_notified", "en",
            new Dictionary<string, string> { ["Name"] = "Olena", ["ClassName"] = "Yoga" });

        Assert.NotNull(template);
        Assert.Equal("New booking for Yoga from Olena.", template!.Text);
    }

    [Fact]
    public void Resolve_MissingRequiredParameter_DegradesToStaticText_WithNoRawPlaceholder()
    {
        var template = Registry().Resolve(
            "booking.host_notified", "en", new Dictionary<string, string> { ["Name"] = "Olena" });

        Assert.NotNull(template);
        Assert.Equal("New booking for your class.", template!.Text);
        Assert.DoesNotContain('{', template.Text);
    }

    [Fact]
    public void Resolve_NoParametersSupplied_DegradesToStaticText()
    {
        var template = Registry().Resolve("booking.host_notified", "en");

        Assert.NotNull(template);
        Assert.Equal("New booking for your class.", template!.Text);
    }

    [Fact]
    public void Resolve_UnparameterizedKey_IgnoresSuppliedParameters()
    {
        var withoutParams = Registry().Resolve("booking.confirmed", "en");
        var withParams = Registry().Resolve(
            "booking.confirmed", "en", new Dictionary<string, string> { ["Name"] = "Olena" });

        Assert.Equal(withoutParams?.Text, withParams?.Text);
    }
}
