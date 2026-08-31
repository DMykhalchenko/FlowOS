// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.Web.Telegram;
using Telegram.Bot;

namespace FlowOS.Tests.Component;

// #4823 — found on the FIRST LIVE RUN, and by nothing before it: the bot sent its message and the person
// got no button. Every layer looked healthy — the markup object constructed, the API call returned, the
// log was clean — because the object was well-formed and simply did not ask for a contact.
//
// A keyboard is only a request for a phone number if `request_contact` reaches Telegram, so that is what
// this asserts: the SERIALIZED payload, not the object graph. An assertion on the object's own properties
// would have passed over the defect exactly as the compiler did.
public sealed class PlatformTelegramKeyboardTests
{
    [Fact]
    public void ContactKeyboard_ActuallyAsksTelegramForTheContact()
    {
        var json = JsonSerializer.Serialize(PlatformTelegramBotSender.ContactKeyboard(), JsonBotAPI.Options);

        Assert.Contains("\"request_contact\":true", json);

        // Compared through a PARSE, not a substring: the serializer escapes Cyrillic as \uXXXX, and an
        // earlier draft of this test asserted the raw string and failed for that reason alone — I nearly
        // read my own bad assertion as the product defect.
        using var parsed = JsonDocument.Parse(json);
        Assert.Equal(PlatformTelegramReplies.ShareContactButton,
            parsed.RootElement.GetProperty("keyboard")[0][0].GetProperty("text").GetString());
    }

    // The live run's actual lesson. A one-time keyboard is hidden by Telegram as soon as the person
    // sends ANY message — not only when they press its button — and that is what emptied the chat on the
    // first real attempt. This bot exists to show one button, so it must outlast the person typing.
    [Fact]
    public void ContactKeyboard_IsNotOneTime()
    {
        var json = JsonSerializer.Serialize(PlatformTelegramBotSender.ContactKeyboard(), JsonBotAPI.Options);
        using var doc = JsonDocument.Parse(json);

        Assert.False(doc.RootElement.TryGetProperty("one_time_keyboard", out var v) && v.GetBoolean());
    }

    // The control: without it, the assertion above would also pass on a payload that carries the field
    // inside no button at all — a keyboard with no rows renders as no keyboard.
    [Fact]
    public void ContactKeyboard_HasExactlyOneButtonInOneRow()
    {
        var json = JsonSerializer.Serialize(PlatformTelegramBotSender.ContactKeyboard(), JsonBotAPI.Options);
        using var doc = JsonDocument.Parse(json);

        var rows = doc.RootElement.GetProperty("keyboard");
        Assert.Equal(1, rows.GetArrayLength());
        Assert.Equal(1, rows[0].GetArrayLength());
    }
}
