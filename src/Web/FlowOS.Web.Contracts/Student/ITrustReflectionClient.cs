// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Web.Student;

/// <summary>«Як пройшло?»: the person's own answer about a finished class. Every operation is about <c>selfActor</c> alone.</summary>
public interface ITrustReflectionClient
{
    /// <summary>The recap, the presence state and the pending trust edges, or null when there is nothing to process (not sealed, window closed, or not a participant).</summary>
    Task<TrustReflectionViewModel?> GetAsync(Guid selfActor, Guid occurrenceId, CancellationToken cancellationToken);

    /// <summary>«Так» of the presence question: a self-attest, or a join for a confirmed booker with no part. «Ні» records nothing about presence: it only finishes the reflection.</summary>
    Task<ConfirmPresenceOutcome> ConfirmPresenceAsync(Guid occurrenceId, Guid selfActor, CancellationToken cancellationToken);

    Task IssueAsync(Guid occurrenceId, Guid selfActor, Guid subject, ActRole edgeKind, TrustSentiment sentiment, CancellationToken cancellationToken);

    /// <summary>The person answered, whatever the answer: this class is not asked about again (#13699). Safe to repeat.</summary>
    Task FinishAsync(Guid occurrenceId, Guid selfActor, CancellationToken cancellationToken);

    /// <summary>«Зараховано» (D20-T9): what this class gave the person; empty means the sheet just closes.</summary>
    Task<ClassCreditView> GetCreditAsync(Guid occurrenceId, Guid selfActor, CancellationToken cancellationToken);
}
