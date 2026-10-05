// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Releases;

// Raised when a release window's changelog is published (#6976, docs/process/project-management/changelog.md →
// "Published means the file is in main and in the deployed image"). Carries everything a consumer needs so none
// has to re-read the changelog file: the audiences that have entries (strings — see ReleaseAudiences, a stable
// JSON shape in the outbox) and the FLOWOS ISSUE NUMBERS of the window, which the feedback-submitter "released"
// leg (#6977) matches against FeedbackSubmission.LinkedIssueNumber.
public sealed record ReleaseNotePublished(
    ReleasePublicationId PublicationId,
    string WindowId,
    IReadOnlyList<string> Audiences,
    IReadOnlyList<int> IssueNumbers,
    DateTimeOffset PublishedAtUtc);
