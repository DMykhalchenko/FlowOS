// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Feedback;

public readonly record struct FeedbackSubmissionId(Guid Value)
{
    public static FeedbackSubmissionId New() => new(Guid.NewGuid());
}
