// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Practitioner.Application.Commands;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Practitioner;

// #7437 / D23-K6 — the SMS leg of an instructor's invitation, over the Platform's ISmsSender.
//
// Asks ISmsChannelAvailability first and resolves ISmsSender only afterwards, for the reason that port
// documents: the sender is a typed HttpClient built at resolve time, so a mistyped BaseUrl throws during
// the resolve, and asking "is there a key at all" must never be what breaks the call. "No key" is an
// ordinary outcome here — the stand without the paid key (staging) lives in it — and answers with the
// outcome the handler turns into the typed error plus the copyable link, never with an exception.
//
// The text is localised in the HOST's language: nothing is known about the language of a person who has
// no account yet (DEC-339 wants the person's language; the invitation is the one message where there is
// none to read).
internal sealed class InstructorInvitationDelivery : IInstructorInvitationDelivery
{
    private readonly ISmsChannelAvailability _availability;
    private readonly IServiceProvider _services;
    private readonly IStringLocalizer<SharedResource> _localizer;
    private readonly ILogger<InstructorInvitationDelivery> _logger;

    public InstructorInvitationDelivery(
        ISmsChannelAvailability availability,
        IServiceProvider services,
        IStringLocalizer<SharedResource> localizer,
        ILogger<InstructorInvitationDelivery> logger)
    {
        _availability = availability;
        _services = services;
        _localizer = localizer;
        _logger = logger;
    }

    public async Task<InstructorInvitationDeliveryOutcome> SendAsync(
        string phone, string inviteeName, string link, CancellationToken cancellationToken)
    {
        if (!_availability.IsConfigured)
            return InstructorInvitationDeliveryOutcome.SmsNotConfigured;

        try
        {
            var sender = _services.GetRequiredService<ISmsSender>();
            var text = _localizer["Sms.practitioner.instructor_invited", inviteeName, link].Value;
            var sent = await sender.SendAsync(new SmsMessage(phone, text), cancellationToken).ConfigureAwait(false);

            return sent ? InstructorInvitationDeliveryOutcome.Sent : InstructorInvitationDeliveryOutcome.SendFailed;
        }
        catch (Exception ex) when (!cancellationToken.IsCancellationRequested)
        {
            _logger.LogWarning(ex, "Instructor invitation SMS could not be sent.");
            return InstructorInvitationDeliveryOutcome.SendFailed;
        }
    }
}
