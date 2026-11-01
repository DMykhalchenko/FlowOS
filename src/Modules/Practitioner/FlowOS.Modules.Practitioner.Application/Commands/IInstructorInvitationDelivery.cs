// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Application.Commands;

// The transport for an instructor's invitation. A port, because SMS lives in Platform and a module cannot
// reference a sibling: the Web composition root implements it over ISmsSender. It reports an outcome
// instead of throwing for the three ordinary situations, so the handler can turn "no SMS key" into a
// typed result the host sees (D23-K6) rather than an exception that hides the link they still need.
public interface IInstructorInvitationDelivery
{
    Task<InstructorInvitationDeliveryOutcome> SendAsync(
        string phone, string inviteeName, string link, CancellationToken cancellationToken);
}

public enum InstructorInvitationDeliveryOutcome
{
    Sent = 0,
    SmsNotConfigured = 1,
    SendFailed = 2,
}
