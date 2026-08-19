// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Hosting;

namespace FlowOS.Web.Security;

// #3021 follow-up — says, once at startup, that the bearer issuer/audience came from built-in defaults
// rather than from configuration.
//
// It exists because the fix for #3021 traded one silence for another. Blank config used to mean "skip
// validation" (a hole); it now means "use the default" (safe) — but a host where the operator simply
// forgot to set them is indistinguishable from one configured on purpose. Nothing is broken; nothing
// says anything either. That is the failure mode this repo keeps re-learning, so it gets a line.
//
// Deliberately a WARNING, not information: this is a state someone should look at and correct, not
// background trivia. Deliberately not an error and not a startup refusal — the defaults are genuinely
// safe, and refusing to boot over them would be the self-inflicted outage #3021 already rejected.
//
// A hosted service rather than a log call inside AddFlowOsAuthentication because that runs while
// services are still being registered, before any logger exists. This runs after the host is built, with
// the real logging pipeline — the message reaches the same place every other operational line does.
internal sealed class JwtConfigurationAnnouncer : IHostedService
{
    private readonly JwtConfigResolution _resolution;
    private readonly ILogger<JwtConfigurationAnnouncer> _logger;

    public JwtConfigurationAnnouncer(JwtConfigResolution resolution, ILogger<JwtConfigurationAnnouncer> logger)
    {
        _resolution = resolution;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (_resolution.AnyFromDefault)
            _logger.LogWarning(
                "Bearer token validation is using BUILT-IN defaults, not configuration: " +
                "issuer={Issuer} (default: {IssuerFromDefault}), audience={Audience} (default: {AudienceFromDefault}). " +
                "Validation is active and this is safe, but it means Auth:Jwt:Issuer/Audience are unset — " +
                "set them explicitly if these values were not intended.",
                _resolution.Issuer,
                _resolution.IssuerFromDefault,
                _resolution.Audience,
                _resolution.AudienceFromDefault);

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}
