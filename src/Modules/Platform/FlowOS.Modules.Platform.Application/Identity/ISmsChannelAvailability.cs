// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Identity;

// #5355 / DEC-122 (channel order reversed by DEC-152) ruling 7 — "may this stand offer an SMS at all", asked by a SURFACE before it renders
// the choice. Separate from ISmsSender on purpose, and the reason is construction, not taste.
//
// ISmsSender is registered as a typed HttpClient whose configure lambda runs when the client is BUILT
// (PlatformInfrastructureExtensions), and that lambda calls `new Uri(BaseUrl)`. A BaseUrl that is
// non-empty but not absolute — `api.turbosms.ua`, say — throws UriFormatException during the DI resolve.
// #5344 was exactly that failure reaching both sign-in doors through a POST handler; injecting ISmsSender
// into the door's markup would have moved it onto the GET that RENDERS the door, so a mistyped setting
// would take the whole page down instead of only the SMS press. This port answers from options alone and
// constructs nothing, so asking the question can never be what breaks the page.
//
// It is not a second source of truth: the implementation and ISmsSender.IsConfigured both read
// TurboSmsOptions.IsConfigured, which is the single definition.
public interface ISmsChannelAvailability
{
    /// True when a send could actually be attempted — the same condition SendPhoneVerificationCodeHandler
    /// refuses on, so a surface gated on this cannot offer what the handler will reject.
    bool IsConfigured { get; }
}
