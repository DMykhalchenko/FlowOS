// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application;

namespace FlowOS.Modules.Notifications.Infrastructure.Email;

// #8027 — where a letter the recipient policy holds back comes to rest, so a person can look at what WOULD have gone out.
public interface IEmailSink
{
    /// Takes one held-back letter. Never throws for a delivery problem: the letter is not sent either way, and a retry of
    /// something that must not leave would only repeat the problem.
    Task DeliverAsync(EmailMessage message, CancellationToken cancellationToken);
}
