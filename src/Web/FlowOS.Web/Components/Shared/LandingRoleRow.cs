// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

// One line of a landing role screen (D35 W20-02…04). A «Як зараз» line has only `Text`; a «Як з FlowOS» answer
// also has a `Title` and an `Icon`. The boards word the phone differently from the desktop — a shorter text, a
// shorter title, and fewer lines — so each line may carry its own phone version and be left out of the phone.
// `Soon` is the board's dashed «незабаром»: a promise the product has not shipped yet is marked, never silent.
public sealed record LandingRoleRow(
    string Text,
    string? PhoneText = null,
    bool PhoneHidden = false,
    string? Title = null,
    string? PhoneTitle = null,
    string? Icon = null,
    bool Soon = false);
