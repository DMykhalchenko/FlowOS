// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Privacy;

// One step of a privacy request: what was done, by whom (a string for the same reason ResolvedBy is one), and when.
// «The spaces are notified (N of M)» is the only step that is counted: Done of Total, complete when they are equal.
// Every other step is Done = Total = 1 from the moment it is recorded.
public sealed record PrivacyRequestStep(PrivacyRequestStepKind Kind, string Actor, DateTimeOffset AtUtc, int Done, int Total)
{
    // «0 of 0» is complete: no space holds the person's data, and the step still has an actor and a time.
    public bool IsComplete => Done == Total;
}
