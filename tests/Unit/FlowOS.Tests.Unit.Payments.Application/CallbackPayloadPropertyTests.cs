// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Text;
using FlowOS.Modules.Payments.Application.Commands;
using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace FlowOS.Tests.Unit.Payments.Application;

// #12624 — the two provider callbacks are parsed BEFORE their signature is checked (#4318), so every byte here comes
// from an anonymous caller, and a parser that throws answers 500 and pages the incidents topic. These are property
// tests: each runs a parser over a few hundred generated inputs and asserts it answers instead of throwing. They are
// also what OpenSSF Scorecard's Fuzzing check recognises for C#.
public sealed class CallbackPayloadPropertyTests
{
    private const int Runs = 500;

    [Property(MaxTest = Runs)]
    public void LiqPay_AnyText_IsAnsweredNotThrown(string? data) =>
        LiqPayCallbackPayload.TryParse(data ?? string.Empty, out _);

    [Property(MaxTest = Runs)]
    public void LiqPay_AnyBase64OfText_IsAnsweredNotThrown(string? json) =>
        LiqPayCallbackPayload.TryParse(Base64(json ?? string.Empty), out _);

    // A number of any size in `amount` or `refund_amount` is either read or «not reported», never an exception:
    // `1e18` hryvnias does not fit the kopecks of a long.
    [Property(MaxTest = Runs)]
    public Property LiqPay_AnAmountOfAnyMagnitude_IsReadOrNotReported() =>
        Prop.ForAll(
            JsonNumbers().ToArbitrary(),
            JsonNumbers().ToArbitrary(),
            (amount, refund) =>
            {
                var data = Base64($$"""{"order_id":"o","status":"success","amount":{{amount}},"refund_amount":{{refund}}}""");
                return LiqPayCallbackPayload.TryParse(data, out var payload) && payload.OrderId == "o";
            });

    [Property(MaxTest = Runs)]
    public Property LiqPay_TheOrderAndStatus_AreReadBackAsSent() =>
        Prop.ForAll(
            ArbMap.Default.ArbFor<NonNull<string>>(),
            ArbMap.Default.ArbFor<NonNull<string>>(),
            (order, status) =>
            {
                var json = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, string>
                {
                    ["order_id"] = order.Get,
                    ["status"] = status.Get,
                });
                return LiqPayCallbackPayload.TryParse(Base64(json), out var payload)
                    && payload.OrderId == order.Get
                    && payload.Status == status.Get;
            });

    [Property(MaxTest = Runs)]
    public void Monobank_AnyBody_IsAnsweredNotThrown(string? body)
    {
        MonobankCallbackPayload.TryParse(body ?? string.Empty, out _);
        MonobankCallbackPayload.ReadAmountKopecks(body ?? string.Empty);
    }

    [Property(MaxTest = Runs)]
    public Property Monobank_AFieldOfAnyJsonKind_IsAnsweredNotThrown() =>
        Prop.ForAll(
            JsonValues().ToArbitrary(),
            JsonValues().ToArbitrary(),
            JsonValues().ToArbitrary(),
            (invoice, status, amount) =>
            {
                var body = $$$"""{"invoiceId":{{{invoice}}},"status":{{{status}}},"amount":{{{amount}}},"walletData":{"cardToken":{{{status}}}}}""";
                MonobankCallbackPayload.TryParse(body, out _);
                MonobankCallbackPayload.ReadAmountKopecks(body);
                return true;
            });

    private static string Base64(string text) => Convert.ToBase64String(Encoding.UTF8.GetBytes(text));

    // A JSON number literal: a signed integer mantissa, an optional fraction and an exponent up to ±400, so the
    // generator reaches past decimal, long and double alike.
    private static Gen<string> JsonNumbers() =>
        from mantissa in Gen.Choose(-999_999, 999_999)
        from fraction in Gen.Choose(0, 99)
        from exponent in Gen.Choose(-400, 400)
        select string.Create(CultureInfo.InvariantCulture, $"{mantissa}.{fraction:D2}e{exponent}");

    private static Gen<string> JsonValues() =>
        Gen.OneOf(
            JsonNumbers(),
            ArbMap.Default.GeneratorFor<NonNull<string>>()
                .Select(s => System.Text.Json.JsonSerializer.Serialize(s.Get)),
            Gen.Elements("null", "true", "false", "[]", "{}", "[1,\"a\"]", "{\"a\":{}}"));
}
